using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Collections.Specialized;
namespace dnSpy.Extension.MCP.UI {
 public partial class McpPanel : UserControl {
  McpViewModel? vm;
  public McpPanel() => InitializeComponent();
  void Ready(object s,RoutedEventArgs e){
   if(vm!=null || !(DataContext is McpViewModel model))return;
   vm=model;
   Secret.Password=vm.NgrokAuthToken;
   vm.LogEntries.CollectionChanged+=Changed;
   Search(this,null!);
  }
  void Detach(object s,RoutedEventArgs e){
   if(vm!=null) vm.LogEntries.CollectionChanged-=Changed;
   vm=null;
   HideToken();
  }
  void OnSecret(object sender,RoutedEventArgs e){
   if(vm!=null && Shown.Visibility!=Visibility.Visible)vm.NgrokAuthToken=Secret.Password;
  }
  void OnText(object sender,TextChangedEventArgs e){
   if(vm!=null && Shown.Visibility==Visibility.Visible)vm.NgrokAuthToken=Shown.Text;
  }
  void HideToken(){
   if(Shown.Visibility!=Visibility.Visible)return;
   Secret.Password=Shown.Text;
   Shown.Visibility=Visibility.Collapsed;
   Shown.Clear();
   Secret.Visibility=Visibility.Visible;
  }
  void Reveal(object s,RoutedEventArgs e){
   if(Shown.Visibility==Visibility.Visible){HideToken();return;}
   Shown.Text=Secret.Password;
   Shown.Visibility=Visibility.Visible;
   Secret.Visibility=Visibility.Collapsed;
  }
  void Step(object s,RoutedEventArgs e){
   var tag=((Button)s).Tag.ToString()!;
   var input=tag.StartsWith("Port")?PortBox:TimeoutBox;
   int.TryParse(input.Text,out int n);
   int change=tag.EndsWith("+")?1:-1;
   input.SetCurrentValue(TextBox.TextProperty,Math.Max(input==PortBox?1:5,Math.Min(input==PortBox?65535:600,n+change)).ToString());
   input.GetBindingExpression(TextBox.TextProperty)?.UpdateSource();
  }
  void Keys(object s,KeyEventArgs e){
   if(e.Key==Key.F && Keyboard.Modifiers==ModifierKeys.Control){Filter.Focus();Filter.SelectAll();e.Handled=true;}
   if(e.Key==Key.Escape && Filter.IsKeyboardFocused){Filter.Clear();e.Handled=true;}
  }
  void Search(object s,TextChangedEventArgs e){
   if(Rows==null)return;
   var q=Filter.Text.Trim();
   Hint.Visibility=q.Length==0?Visibility.Visible:Visibility.Collapsed;
   Rows.Items.Filter=item=>item is McpViewModel.Entry r && (r.Time+" "+r.Label+" "+r.Message+" "+r.Duration).IndexOf(q,StringComparison.OrdinalIgnoreCase)>=0;
  }
  void Changed(object? s,NotifyCollectionChangedEventArgs e)=>ScrollEnd(this,null!);
  void ScrollEnd(object s,RoutedEventArgs e){
   if(Auto?.IsChecked!=true)return;
   Dispatcher.InvokeAsync(()=>{
    if(Rows.Items.Count>0 && Auto.IsChecked==true)Rows.ScrollIntoView(Rows.Items[Rows.Items.Count-1]);
   });
  }
 }
}