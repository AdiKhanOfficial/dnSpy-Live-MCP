using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media.Imaging;
using System.Collections.Generic;
using dnlib.DotNet;
using dnSpy.Contracts.Documents.Tabs;
using dnSpy.Contracts.Menus;
using Newtonsoft.Json.Linq;

namespace dnSpy.Extension.MCP.Server {
 sealed partial class McpToolHandler {
  public IEnumerable<Lazy<IMenuItem>> Commands = Array.Empty<Lazy<IMenuItem>>();
  public void LocalHistory(string name) {
   if(ReadOnly || Paused || (name!="undo" && name!="redo"))return;
   try {Activity?.Invoke(Native(name,null));}catch(Exception e){Activity?.Invoke("Failed • "+e.Message);}
  }
  public volatile int Mode=1, TimeoutSeconds=60;
  public volatile bool Paused;
  public volatile int Permission;
  public bool ReadOnly => Permission==0;
  internal static bool RequiresApproval(int policy,string name) =>
   policy==2 || (policy==1 && writes.Contains(name)) || (name=="capture_window" && policy!=3);
  public event Action<string>? Activity;
  readonly SemaphoreSlim gate=new SemaphoreSlim(1,1);
  CancellationTokenSource stop=new CancellationTokenSource();
  public void Cancel() => Interlocked.Exchange(ref stop,new CancellationTokenSource()).Cancel();
  static readonly string[] writes="load_assembly replace_string replace_number nop_instructions set_method_return add_type add_method add_field remove_member rename replace_method_il save_assembly create_assembly open_edit_class open_edit_method set_editor_text compile undo redo create_backup restore_backup export_project".Split(' ');
  static readonly string[] extra="focus_window expand_tree select_node scroll_to_line highlight_code select_text open_tab close_tab list_tabs get_selection capture_window refresh_document open_edit_method open_edit_class get_editor_text set_editor_text compile get_errors preview_diff undo redo create_backup restore_backup find_references find_callers find_callees get_call_graph search_strings export_project get_resources".Split(' ');
  static void AddLiveTools(JArray tools) {
   foreach(var name in extra) {
    string fields="", hint=name.Replace('_',' ');
    switch(name) {
     case "expand_tree": case "select_node": case "open_tab": case "open_edit_class": fields="typeName"; break;
     case "open_edit_method": case "find_references": case "find_callers": case "find_callees": case "get_call_graph": fields="typeName methodName"; break;
     case "get_resources": case "create_backup": case "export_project": fields="assemblyName"; break;
     case "restore_backup": fields="path outputPath"; hint="Restore .bak to a new file"; break;
     case "search_strings": fields="query"; break;
     case "set_editor_text": case "preview_diff": fields="text"; hint+=" in active dnSpy edit dialog"; break;
     case "scroll_to_line": case "highlight_code": case "select_text":fields="line"; hint+=" (1-based line and column, default whole line)";break;
     case "undo": case "redo": hint+=" via native dnSpy history only"; break;
     case "capture_window": hint="Capture main dnSpy window with local consent";break;
    }
    var props=new JObject();
    foreach(var field in fields.Split(new[]{' '},StringSplitOptions.RemoveEmptyEntries)) props[field]=MakeParam(field=="line"?"integer":"string",field);
    var opt=new JObject();
    if(fields=="line") { opt["column"]=MakeParam("integer","Start column"); opt["length"]=MakeParam("integer","Characters"); }
    if(fields=="typeName" && name!="open_edit_class") opt["methodName"]=MakeParam("string","Optional method");
    tools.Add(MakeToolWithOptional(name,hint,props,opt));
   }
   foreach(JObject tool in tools) tool["inputSchema"]!["properties"]!["ui"]=new JObject {
    ["type"]="object",["properties"]=new JObject {
     ["followAI"]=MakeParam("boolean","Follow named types and methods"),
     ["activateWindow"]=MakeParam("boolean","Activate dnSpy"),
     ["openTab"]=MakeParam("boolean","Use a new tab"),
     ["expandTree"]=MakeParam("boolean","Expand target"),
     ["highlightColor"]=MakeParam("string","Hex #RRGGBB"),
     ["highlightDurationMs"]=MakeParam("integer","250 to 10000 ms"),
     ["highlight"]=MakeParam("boolean","Select target in viewer")
    }};
  }
  CancellationToken scan;
  public async Task<JObject> RunAsync(JObject? request,Func<bool> connected) {
   string name=request?["name"]?.ToString()??"";
   var args=request?["arguments"] as JObject??new JObject();
   if(Paused) return Error("Session paused");
   using var source=CancellationTokenSource.CreateLinkedTokenSource(stop.Token);
   source.CancelAfter(TimeSpan.FromSeconds(TimeoutSeconds));
   var token=source.Token;
   bool entered=false;
   var clock=System.Diagnostics.Stopwatch.StartNew();
   try {
    await gate.WaitAsync(token); entered=true; scan=token;
    var app=Application.Current.Dispatcher;
    var mutating=writes.Contains(name);
    if(!System.Text.RegularExpressions.Regex.IsMatch(name,@"^[a-z_]{1,50}$")) return Error("Invalid name");
    Activity?.Invoke("Running "+name);
    var result=await app.InvokeAsync(()=>{
     if(Paused || !connected() || (ReadOnly && mutating)) return Error("Blocked by session controls");
     if(RequiresApproval(Permission,name)) {
      string detail=name=="capture_window"?"Share visible dnSpy window with the connected client?":args.ToString();
      if(name=="set_editor_text")detail=Editor("preview_diff",args);
      if(!(name=="set_editor_text"?Review(detail):Confirm(name,detail))) return Error("Cancelled locally");
     }
     token.ThrowIfCancellationRequested();
     if(Paused || !connected() || (ReadOnly && mutating)) return Error("Blocked");
     if(name=="capture_window") return Capture();
     var ui=args["ui"] as JObject;
     if(Mode!=0 && !extra.Contains(name) && name!="navigate_to" && args.Str("typeName")!="" && ui?["followAI"]?.Value<bool>()!=false) {
      var t=FindType(args.Str("typeName"));
      if(t!=null) {
       var m=FindMethod(t,args.Str("methodName"));
       ShowTarget((object?)m??t,ui);
      }
     }
     var reply=CallTool(request);
     var msg=reply["content"]?[0]?["text"]?.ToString()??"";
     if(!extra.Contains(name) && System.Text.RegularExpressions.Regex.IsMatch(msg,@"^(Error |Failed |Invalid |No output |(?:Assembly|Type|Method|Field|Event|Property|Member) not found:)")) reply["isError"]=true;
     return reply;
    },System.Windows.Threading.DispatcherPriority.Background,token);
    Activity?.Invoke((result.Bool("isError")?"Failed ":"Done ")+name+"  •  "+clock.ElapsedMilliseconds+" ms");
    return result;
   } catch(OperationCanceledException) { Activity?.Invoke("Blocked • cancelled or timed out");return Error("Cancelled or timed out"); }
   catch(Exception e) {Activity?.Invoke("Failed • "+e.GetType().Name);return Error(e.GetBaseException().Message);}
   finally { if(entered) gate.Release(); }
  }
  static bool Review(string diff) {
   var win=new Window{Title="Review editor changes",Width=850,Height=560,WindowStartupLocation=WindowStartupLocation.CenterScreen,Background=System.Windows.Media.Brushes.MidnightBlue};
   var panel=new System.Windows.Controls.DockPanel();
   var bar=new System.Windows.Controls.StackPanel{Orientation=System.Windows.Controls.Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right};
   var apply=new System.Windows.Controls.Button{Content="Apply changes",Padding=new Thickness(15,6,15,6),Margin=new Thickness(6)};
   apply.Click+=(s,e)=>win.DialogResult=true;
   bar.Children.Add(apply);bar.Children.Add(new System.Windows.Controls.Button{Content="Cancel",IsCancel=true,Margin=new Thickness(6),Padding=new Thickness(15,6,15,6)});
   System.Windows.Controls.DockPanel.SetDock(bar,System.Windows.Controls.Dock.Bottom);panel.Children.Add(bar);
   var box=new System.Windows.Controls.RichTextBox{IsReadOnly=true,Background=new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(16,22,34)),VerticalScrollBarVisibility=System.Windows.Controls.ScrollBarVisibility.Auto,FontFamily=new System.Windows.Media.FontFamily("Consolas")};
   var p=new System.Windows.Documents.Paragraph();
   foreach(var line in diff.Split('\n'))p.Inlines.Add(new System.Windows.Documents.Run(line+"\n"){Foreground=line.StartsWith("+ ")?System.Windows.Media.Brushes.Aquamarine:line.StartsWith("- ")?System.Windows.Media.Brushes.LightCoral:System.Windows.Media.Brushes.LightSkyBlue});
   box.Document.Blocks.Clear();box.Document.Blocks.Add(p);panel.Children.Add(box);win.Content=panel;
   return win.ShowDialog()==true;
  }
  static void Flash(Microsoft.VisualStudio.Text.Editor.IWpfTextView view,JObject? ui) {
   if(ui?["highlight"]?.Value<bool>()==false || view.Selection.IsEmpty)return;
   var span=view.Selection.StreamSelectionSpan.SnapshotSpan;
   var color=ui?.Str("highlightColor")??"";
   if(!System.Text.RegularExpressions.Regex.IsMatch(color,"^#[0-9a-fA-F]{6}$"))color="#509AFF";
   var brush=new System.Windows.Media.SolidColorBrush((System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString(color)){Opacity=.32};
   var duration=Math.Max(250,Math.Min(10000,ui?["highlightDurationMs"]?.Value<int>()??1800));
   view.VisualElement.Dispatcher.InvokeAsync(async ()=>{
    try {
     if(view.IsClosed || view.TextSnapshot!=span.Snapshot)return;
     var geometry=view.TextViewLines.GetMarkerGeometry(span);
     if(geometry==null)return;
     var layer=view.GetAdornmentLayer(Microsoft.VisualStudio.Text.Editor.PredefinedAdornmentLayers.TextMarker);
     var mark=new System.Windows.Shapes.Path{Data=geometry,Fill=brush,IsHitTestVisible=false};
     if(layer.AddAdornment(Microsoft.VisualStudio.Text.Editor.AdornmentPositioningBehavior.TextRelative,span,mark,mark,null)){
      await Task.Delay(duration);
      if(!view.IsClosed)layer.RemoveAdornment(mark);
     }
    }catch(InvalidOperationException){}catch(ArgumentException){}
   },System.Windows.Threading.DispatcherPriority.Loaded);
  }
  static bool Confirm(string name,string detail) => MessageBox.Show(detail.Length>3000?detail.Substring(0,3000)+"…":detail,"dnSpy MCP • "+name,MessageBoxButton.YesNo,MessageBoxImage.Warning,MessageBoxResult.No)==MessageBoxResult.Yes;
  void ProtectOutput(string path) {
   if(!File.Exists(path))return;
   if(Permission!=3 && !Confirm("Overwrite and keep backup?",Path.GetFullPath(path))) throw new OperationCanceledException();
   scan.ThrowIfCancellationRequested();
   if(ReadOnly || Paused)throw new OperationCanceledException();
   Backup(path);
  }
  static string Backup(string path) {
   var dest=path+"."+Guid.NewGuid().ToString("N")+".bak";
   File.Copy(path,dest);return dest;
  }
  static JObject Capture() {
   var w=Application.Current.MainWindow;
   var bmp=new RenderTargetBitmap((int)w.ActualWidth,(int)w.ActualHeight,96,96,System.Windows.Media.PixelFormats.Pbgra32);
   bmp.Render(w);var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(bmp));
   using var ms=new MemoryStream();png.Save(ms);
   return new JObject {["content"]=new JArray(new JObject {["type"]="image",["mimeType"]="image/png",["data"]=Convert.ToBase64String(ms.ToArray())})};
  }
  void ShowTarget(object target,JObject? ui,bool newTab=false) {
   if(ui?.Bool("activateWindow")==true) Application.Current.MainWindow.Activate();
   var node=TreeView.FindNode(target);
   if(node!=null && ui?["expandTree"]?.Value<bool>()!=false) node.TreeNode.IsExpanded=true;
   documentTabService.FollowReference(target,newTab||ui?.Bool("openTab")==true,true,_=>{
    if(ui?["highlight"]?.Value<bool>()!=false) {
     var view=documentTabService.ActiveTab.TryGetDocumentViewer();
     view?.MoveCaretToReference(target);
     if(view!=null)Flash(view.TextView,ui);
    }
   });
  }
  string LiveTool(string name,JObject a) {
   if(!extra.Contains(name)) throw new ArgumentException("Unknown tool");
   var tab=documentTabService.ActiveTab;
   var viewer=tab.TryGetDocumentViewer();
   switch(name) {
    case "focus_window":return Application.Current.MainWindow.Activate().ToString();
    case "list_tabs":return string.Join("\n",documentTabService.SortedTabs.Select(t=>(t==tab?"* ":"  ")+t.Content.Title));
    case "close_tab":(tab??throw new Exception("No tab")).Close();return "Closed";
    case "refresh_document":documentTabService.Refresh(new[]{tab??throw new Exception("No tab")});return "Refresh requested";
    case "get_selection":return viewer?.Selection.StreamSelectionSpan.SnapshotSpan.GetText()??throw new Exception("No viewer");
    case "select_text":case "scroll_to_line":case "highlight_code":
     if(viewer==null)throw new Exception("No viewer");
     var line=viewer.TextView.TextSnapshot.GetLineFromLineNumber(a.Int("line")-1);
     int col=Math.Max(0,a.Int("column")-1);
     int len=a["length"]==null?line.Length-col:a.Int("length");
     if(col>line.Length||len<0||len>line.Length-col)throw new ArgumentException("Invalid selection");
     if(name=="scroll_to_line")viewer.MoveCaretToPosition(line.Start.Position+col);
     else {viewer.MoveCaretToSpan(line.Start.Position+col,len); Flash(viewer.TextView,a["ui"] as JObject);}
     return line.GetText();
    case "restore_backup":
     string path=a.Str("path");
     if(!path.EndsWith(".bak",StringComparison.OrdinalIgnoreCase))throw new Exception("Expected .bak");
     File.Copy(path,a.Str("outputPath"));return "Restored to new file";
    case "get_resources":case "create_backup":case "export_project":
     var mod=FindModule(a.Str("assemblyName"))??throw new Exception("Module not loaded");
     if(name=="create_backup")return Backup(mod.Location);
     if(name=="get_resources")return string.Join("\n",mod.Resources.Select(r=>r.ResourceType+" • "+r.Name));
     return Native(name,mod);
    case "undo": case "redo": return Native(name,null);
    case "compile":case "get_errors":case "get_editor_text":case "set_editor_text":case "preview_diff":return Editor(name,a);
    case "search_strings":return Analyze(name,null,a.Str("query"));
   }
   var type=FindType(a.Str("typeName"))??throw new Exception("Type not found");
   var method=a.Str("methodName")==""?null:type.Methods.SingleOrDefault(m=>m.FullName==a.Str("methodName") || m.Name.String==a.Str("methodName"))??throw new Exception("Method not found. For overloads supply full signature.");
   object target=(object?)method??type;
   switch(name) {
    case "expand_tree":case "select_node":case "open_tab":
     ShowTarget(target,a["ui"] as JObject,name=="open_tab");return "Navigation requested";
    case "open_edit_class":case "open_edit_method":return Native(name,target);
    default:return Analyze(name,method??throw new Exception("Method required"),"");
   }
  }
  string Analyze(string name,MethodDef? target,string query) {
   var rows=new HashSet<string>();
   foreach(var doc in DocumentService.GetDocuments()) {
    var mod=doc.ModuleDef;if(mod==null)continue;
    foreach(var t in mod.GetTypes()) foreach(var m in t.Methods) {
     scan.ThrowIfCancellationRequested();
     if(!m.HasBody || (name=="find_callees" && m!=target))continue;
     foreach(var i in m.Body.Instructions) {
      if(name=="search_strings") {
       if(i.Operand is string s && MatchesQuery(s,query))rows.Add(m.FullName+" • "+s);
      } else if(i.Operand is IMethod dst) {
       bool call=i.OpCode.FlowControl==dnlib.DotNet.Emit.FlowControl.Call;
       bool incoming=dst.FullName==target!.FullName && dst.DeclaringType?.DefinitionAssembly?.FullName==target.Module.Assembly?.FullName;
       if(name=="find_references"?incoming:call&&((name!="find_callers"&&m==target)||(name!="find_callees"&&incoming)))
        rows.Add(m.FullName+" → "+dst.FullName+" ["+i.OpCode+"]");
      }
      if(rows.Count>=500)return string.Join("\n",rows)+"\nLimit: 500";
     }
    }
   }
   return string.Join("\n",rows);
  }
  IMenuItem Menu(string suffix) {
   foreach(var lazy in Commands) {
    IMenuItem item;
    try { item=lazy.Value; } catch {continue;}
    if(item.GetType().FullName!.EndsWith("."+suffix,StringComparison.Ordinal))return item;
   }
   throw new Exception("Native command unavailable: "+suffix);
  }
  string Native(string name,object? target) {
   if(target==null) {
    var cmd=((MenuItemCommand)Menu(name=="undo"?"UndoMainMenuEntryCommand":"RedoMainMenuEntryCommand")).Command;
    if(!cmd.CanExecute(null))throw new Exception("No native history available");
    cmd.Execute(null); return "Executed "+name;
   }
   var node=TreeView.FindNode(target)??throw new Exception("Cannot select target");
   TreeView.TreeView.SelectItems(new[]{node});
   Action run;
   if(name=="export_project") {
    var item=Menu("ExportProjectCommand");
    run=()=>item.Execute(null!);
   } else {
    var item=Menu((name=="open_edit_class"?"EditClassCommand":"EditMethodBodyCodeCommand")+"+EditMenuCommand");
    var t=item.GetType();
    var ctx=t.GetMethod("CreateContext",Type.EmptyTypes)!.Invoke(item,null)??throw new Exception("No editor context");
    var types=new[]{ctx.GetType()};
    if(!Equals(true,t.GetMethod("IsVisible",types)!.Invoke(item,new[]{ctx})))throw new Exception("Editor unavailable");
    run=()=>t.GetMethod("Execute",types)!.Invoke(item,new[]{ctx});
   }
   var cancel=stop.Token;
   Application.Current.Dispatcher.InvokeAsync(()=>{
    if(cancel.IsCancellationRequested||ReadOnly||Paused)return;
    try{run();}catch(Exception e){Activity?.Invoke("Failed "+name+" • "+e.GetBaseException().GetType().Name);}
   });
   return "Queued native dialog. Confirm readiness before editing.";
  }
  static object Prop(object o,string key)=>o.GetType().GetProperty(key)?.GetValue(o)??throw new Exception("Editor unavailable or still loading: "+key);
  static string Editor(string name,JObject a) {
   var vm=Application.Current.Windows.OfType<Window>().SingleOrDefault(w=>w.IsVisible && w.GetType().Name=="EditCodeDlg")?.DataContext??throw new Exception("Open one native edit dialog first");
   if(name=="compile") {
    var cmd=(System.Windows.Input.ICommand)Prop(vm,"CompileCommand");
    if(!cmd.CanExecute(null))throw new Exception("Compiler busy");
    cmd.Execute(null);return "Compilation requested. Check diagnostics or refreshed document.";
   }
   if(name=="get_errors")return string.Join("\n",((System.Collections.IEnumerable)Prop(vm,"Diagnostics")).Cast<object>().Select(d=>Prop(d,"Code")+" line "+Prop(d,"Line")+" "+Prop(d,"Description")));
   var view=(Microsoft.VisualStudio.Text.Editor.ITextView)Prop(Prop(vm,"SelectedDocument"),"TextView");
   var original=view.TextSnapshot.GetText();
   if(name=="get_editor_text")return original;
   var proposed=a.Str("text");
   if(a["text"]==null)throw new Exception("Text required");
   if(name=="preview_diff") {
    var old=original.Split('\n');var next=proposed.Split('\n');
    return string.Join("\n",Enumerable.Range(0,Math.Max(old.Length,next.Length)).Where(i=>old.ElementAtOrDefault(i)!=next.ElementAtOrDefault(i)).Select(i=>$"@@ {i+1} @@\n- {old.ElementAtOrDefault(i)}\n+ {next.ElementAtOrDefault(i)}"));
   }
   view.TextBuffer.Replace(new Microsoft.VisualStudio.Text.Span(0,original.Length),proposed);
   if(view.TextSnapshot.GetText()!=proposed)throw new Exception("Edit rejected");
   return "Updated editor buffer";
  }
 }
}