using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows;
using dnlib.DotNet;
using dnlib.DotNet.Emit;
using dnlib.DotNet.Writer;
using dnSpy.Contracts.Decompiler;
using dnSpy.Contracts.Documents;
using dnSpy.Contracts.Documents.Tabs;
using dnSpy.Contracts.Documents.TreeView;
using Newtonsoft.Json.Linq;

namespace dnSpy.Extension.MCP.Server {
	sealed partial class McpToolHandler {
		readonly IDocumentTabService documentTabService;
		readonly IDecompilerService decompilerService;

		public McpToolHandler(IDocumentTabService documentTabService, IDecompilerService decompilerService) {
			this.documentTabService = documentTabService;
			this.decompilerService = decompilerService;
		}

		IDsDocumentService DocumentService => documentTabService.DocumentTreeView.DocumentService;
		IDocumentTreeView TreeView => documentTabService.DocumentTreeView;
		IDecompiler Decompiler => decompilerService.Decompiler;

		public JObject ListTools() {
			var tools = new JArray {
				// === Analysis Tools ===
				MakeTool("list_assemblies", "List all assemblies currently loaded in dnSpy",
					new JObject()),
				MakeTool("get_assembly_info", "Get detailed information about a loaded assembly (version, references, attributes)",
					new JObject {
						["assemblyName"] = MakeParam("string", "Name or partial name of the assembly")
					}),
				MakeTool("list_namespaces", "List all namespaces in an assembly",
					new JObject {
						["assemblyName"] = MakeParam("string", "Name or partial name of the assembly")
					}),
				MakeTool("list_types", "List all types in a namespace of an assembly",
					new JObject {
						["assemblyName"] = MakeParam("string", "Name or partial name of the assembly"),
						["namespace"] = MakeParam("string", "Namespace name (empty string for global namespace)")
					}),
				MakeTool("list_members", "List all members (methods, fields, properties, events) of a type",
					new JObject {
						["typeName"] = MakeParam("string", "Full type name including namespace, e.g. System.String")
					}),
				MakeTool("decompile_type", "Decompile a type to C# source code",
					new JObject {
						["typeName"] = MakeParam("string", "Full type name including namespace")
					}),
				MakeTool("decompile_method", "Decompile a specific method to C# source code",
					new JObject {
						["typeName"] = MakeParam("string", "Full type name including namespace"),
						["methodName"] = MakeParam("string", "Method name")
					}),
				MakeTool("search", "Search for types, methods, fields, properties across all loaded assemblies",
					new JObject {
						["query"] = MakeParam("string", "Search query (name or partial name)"),
						["kind"] = MakeParam("string", "Kind of member to search: type, method, field, property, event, or all")
					}),
				MakeTool("navigate_to", "Navigate dnSpy UI to show a specific type or method (user will see it)",
					new JObject {
						["typeName"] = MakeParam("string", "Full type name including namespace"),
						["memberName"] = MakeParam("string", "Optional: specific member name to navigate to")
					}),
				MakeTool("get_type_hierarchy", "Get inheritance hierarchy (base types and interfaces) for a type",
					new JObject {
						["typeName"] = MakeParam("string", "Full type name including namespace")
					}),
				MakeTool("load_assembly", "Load a .NET assembly file into dnSpy",
					new JObject {
						["path"] = MakeParam("string", "Full file path to the assembly (.dll or .exe)")
					}),
				MakeTool("get_current_document", "Get the decompiled source code currently displayed in the active dnSpy tab",
					new JObject()),

				// === IL Viewing ===
				MakeTool("get_il_body", "Get the IL instructions of a method (needed before editing IL)",
					new JObject {
						["typeName"] = MakeParam("string", "Full type name including namespace"),
						["methodName"] = MakeParam("string", "Method name")
					}),

				// === Code Editing (High-level) ===
				MakeTool("replace_string", "Replace a string literal value in a method body",
					new JObject {
						["typeName"] = MakeParam("string", "Full type name"),
						["methodName"] = MakeParam("string", "Method name"),
						["oldValue"] = MakeParam("string", "The existing string to replace"),
						["newValue"] = MakeParam("string", "The new string value")
					}),
				MakeTool("replace_number", "Replace a numeric constant (int) in a method body",
					new JObject {
						["typeName"] = MakeParam("string", "Full type name"),
						["methodName"] = MakeParam("string", "Method name"),
						["oldValue"] = MakeParam("integer", "The existing integer value to replace"),
						["newValue"] = MakeParam("integer", "The new integer value")
					}),
				MakeTool("nop_instructions", "NOP out (remove) IL instructions at specified indices. Use get_il_body first to see indices.",
					new JObject {
						["typeName"] = MakeParam("string", "Full type name"),
						["methodName"] = MakeParam("string", "Method name"),
						["indices"] = MakeParam("string", "Comma-separated instruction indices to NOP, e.g. '3,4,5'")
					}),
				MakeTool("set_method_return", "Override a method to always return a constant value (clears existing body)",
					new JObject {
						["typeName"] = MakeParam("string", "Full type name"),
						["methodName"] = MakeParam("string", "Method name"),
						["returnType"] = MakeParam("string", "Return type: void, int, string, bool, null, long, float, double"),
						["value"] = MakeParam("string", "The constant value to return (ignored for void/null)")
					}),

				// === Structural Editing ===
				MakeToolWithOptional("add_type", "Add a new type (class/struct/interface/enum) to an assembly",
					new JObject {
						["assemblyName"] = MakeParam("string", "Name of the target assembly"),
						["name"] = MakeParam("string", "Type name (without namespace)")
					},
					new JObject {
						["namespace"] = MakeParam("string", "Namespace (default: empty)"),
						["kind"] = MakeParam("string", "Type kind: class, struct, interface, enum (default: class)"),
						["access"] = MakeParam("string", "Access: public, internal (default: public)")
					}),
				MakeToolWithOptional("add_method", "Add a new method to a type (created with an empty/default body)",
					new JObject {
						["typeName"] = MakeParam("string", "Full type name"),
						["name"] = MakeParam("string", "Method name")
					},
					new JObject {
						["returnType"] = MakeParam("string", "Return type: void, int, string, bool, object, etc. (default: void)"),
						["parameters"] = MakeParam("string", "Parameters as 'type name, type name', e.g. 'int x, string y'"),
						["access"] = MakeParam("string", "Access: public, private, protected, internal (default: public)"),
						["isStatic"] = MakeParam("boolean", "Whether the method is static (default: false)")
					}),
				MakeToolWithOptional("add_field", "Add a new field to a type",
					new JObject {
						["typeName"] = MakeParam("string", "Full type name"),
						["name"] = MakeParam("string", "Field name"),
						["fieldType"] = MakeParam("string", "Field type: int, string, bool, object, etc.")
					},
					new JObject {
						["access"] = MakeParam("string", "Access: public, private, protected, internal (default: private)"),
						["isStatic"] = MakeParam("boolean", "Whether the field is static (default: false)")
					}),
				MakeTool("remove_member", "Remove a type, method, field, property, or event",
					new JObject {
						["typeName"] = MakeParam("string", "Full type name (if removing the type itself, only this is needed)"),
						["memberName"] = MakeParam("string", "Member name to remove (empty to remove the type itself)"),
						["memberKind"] = MakeParam("string", "Kind: type, method, field, property, event (default: auto-detect)")
					}),
				MakeTool("rename", "Rename a type, method, field, property, or event",
					new JObject {
						["typeName"] = MakeParam("string", "Full type name"),
						["memberName"] = MakeParam("string", "Current member name (empty to rename the type itself)"),
						["newName"] = MakeParam("string", "New name")
					}),

				// === Advanced IL Editing ===
				MakeToolWithOptional("replace_method_il", "Replace the entire IL body of a method with new instructions. Use get_il_body first.",
					new JObject {
						["typeName"] = MakeParam("string", "Full type name"),
						["methodName"] = MakeParam("string", "Method name"),
						["instructions"] = MakeParam("string", "JSON array of instructions: [{\"op\":\"ldstr\",\"operand\":\"hello\"},{\"op\":\"ret\"}]. Supported opcodes: nop, ret, pop, dup, ldnull, throw, ldc.i4/i8/r4/r8, ldstr, ldarg.0-3, ldloc.0-3, stloc.0-3, add, sub, mul, div, ceq, cgt, clt, br, brfalse, brtrue (operand=target index), call, callvirt, newobj (operand='Type::Method(Params)'), ldfld, stfld, ldsfld, stsfld (operand='Type::Field'), box, castclass, isinst (operand='TypeName'), conv.i4/i8/r4/r8")
					},
					new JObject {
						["locals"] = MakeParam("string", "JSON array of local variable types: [\"int\",\"string\",\"bool\"]")
					}),

				// === Build / Save ===
				MakeTool("save_assembly", "Save a modified assembly to disk as .exe or .dll",
					new JObject {
						["assemblyName"] = MakeParam("string", "Name of the assembly to save"),
						["outputPath"] = MakeParam("string", "Full output file path (.dll or .exe)")
					}),
				MakeToolWithOptional("create_assembly", "Create a brand new .NET assembly and save it to disk",
					new JObject {
						["name"] = MakeParam("string", "Assembly name (e.g. MyApp)"),
						["outputPath"] = MakeParam("string", "Full output file path (.dll or .exe)")
					},
					new JObject {
						["kind"] = MakeParam("string", "Assembly kind: dll or exe (default: dll)"),
						["namespace"] = MakeParam("string", "Default namespace for the main class (exe only)")
					}),
			};
			AddLiveTools(tools);
			return new JObject { ["tools"] = tools };
		}

		public JObject CallTool(JObject? @params) {
			var toolName = @params?["name"]?.ToString();
			var args = @params?["arguments"] as JObject ?? new JObject();

			try {
				switch (toolName) {
					// Analysis
					case "list_assemblies": return Ok(ListAssemblies());
					case "get_assembly_info": return Ok(GetAssemblyInfo(args.Str("assemblyName")));
					case "list_namespaces": return Ok(ListNamespaces(args.Str("assemblyName")));
					case "list_types": return Ok(ListTypes(args.Str("assemblyName"), args.Str("namespace")));
					case "list_members": return Ok(ListMembers(args.Str("typeName")));
					case "decompile_type": return Ok(DecompileType(args.Str("typeName")));
					case "decompile_method": return Ok(DecompileMethod(args.Str("typeName"), args.Str("methodName")));
					case "search": return Ok(Search(args.Str("query"), args.Str("kind")));
					case "navigate_to": return Ok(NavigateTo(args.Str("typeName"), args.Str("memberName")));
					case "get_type_hierarchy": return Ok(GetTypeHierarchy(args.Str("typeName")));
					case "load_assembly": return Ok(LoadAssembly(args.Str("path")));
					case "get_current_document": return Ok(GetCurrentDocument());
					// IL Viewing
					case "get_il_body": return Ok(GetILBody(args.Str("typeName"), args.Str("methodName")));
					// Code Editing
					case "replace_string": return Ok(ReplaceString(args.Str("typeName"), args.Str("methodName"), args.Str("oldValue"), args.Str("newValue")));
					case "replace_number": return Ok(ReplaceNumber(args.Str("typeName"), args.Str("methodName"), args.Int("oldValue"), args.Int("newValue")));
					case "nop_instructions": return Ok(NopInstructions(args.Str("typeName"), args.Str("methodName"), args.Str("indices")));
					case "set_method_return": return Ok(SetMethodReturn(args.Str("typeName"), args.Str("methodName"), args.Str("returnType"), args.Str("value")));
					// Structural Editing
					case "add_type": return Ok(AddType(args.Str("assemblyName"), args.Str("namespace"), args.Str("name"), args.Str("kind"), args.Str("access")));
					case "add_method": return Ok(AddMethod(args.Str("typeName"), args.Str("name"), args.Str("returnType"), args.Str("parameters"), args.Str("access"), args.Bool("isStatic")));
					case "add_field": return Ok(AddField(args.Str("typeName"), args.Str("name"), args.Str("fieldType"), args.Str("access"), args.Bool("isStatic")));
					case "remove_member": return Ok(RemoveMember(args.Str("typeName"), args.Str("memberName"), args.Str("memberKind")));
					case "rename": return Ok(Rename(args.Str("typeName"), args.Str("memberName"), args.Str("newName")));
					// Advanced IL
					case "replace_method_il": return Ok(ReplaceMethodIL(args.Str("typeName"), args.Str("methodName"), args.Str("instructions"), args.Str("locals")));
					// Build / Save
					case "save_assembly": return Ok(SaveAssembly(args.Str("assemblyName"), args.Str("outputPath")));
					case "create_assembly": return Ok(CreateAssembly(args.Str("name"), args.Str("outputPath"), args.Str("kind"), args.Str("namespace")));
					default: return Ok(LiveTool(toolName ?? "",args));
				}
			}
			catch (Exception ex) {
				return Error(ex.Message);
			}
		}

		// ==================== Analysis Tools ====================

		string ListAssemblies() {
			var sb = new StringBuilder();
			foreach (var doc in DocumentService.GetDocuments()) {
				var mod = doc.ModuleDef;
				if (mod == null) continue;
				var asm = mod.Assembly;
				sb.AppendLine(asm != null
					? $"[Assembly] {asm.FullName} | {mod.Location}"
					: $"[Module] {mod.Name} | {mod.Location}");
			}
			return sb.Length == 0 ? "No assemblies loaded." : sb.ToString();
		}

		string GetAssemblyInfo(string name) {
			var mod = FindModule(name);
			if (mod == null) return $"Assembly not found: {name}";
			var sb = new StringBuilder();
			var asm = mod.Assembly;
			if (asm != null) {
				sb.AppendLine($"Name: {asm.FullName}");
				sb.AppendLine($"Version: {asm.Version}");
				sb.AppendLine($"Culture: {(string.IsNullOrEmpty(asm.Culture) ? "neutral" : asm.Culture)}");
				sb.AppendLine($"PublicKeyToken: {(asm.PublicKeyToken == null ? "null" : BitConverter.ToString(asm.PublicKeyToken.Data).Replace("-", "").ToLowerInvariant())}");
			}
			sb.AppendLine($"Runtime: {mod.RuntimeVersion}");
			sb.AppendLine($"Location: {mod.Location}");
			sb.AppendLine($"Types: {mod.Types.Count}");
			sb.AppendLine();
			sb.AppendLine("--- References ---");
			foreach (var r in mod.GetAssemblyRefs())
				sb.AppendLine($"  {r.FullName}");
			return sb.ToString();
		}

		string ListNamespaces(string name) {
			var mod = FindModule(name);
			if (mod == null) return $"Assembly not found: {name}";
			var namespaces = mod.Types.Select(t => t.Namespace.String).Distinct().OrderBy(n => n).ToList();
			var sb = new StringBuilder();
			sb.AppendLine($"Namespaces in {mod.Name} ({namespaces.Count}):");
			foreach (var ns in namespaces)
				sb.AppendLine($"  {(string.IsNullOrEmpty(ns) ? "<global>" : ns)}");
			return sb.ToString();
		}

		string ListTypes(string assemblyName, string ns) {
			var mod = FindModule(assemblyName);
			if (mod == null) return $"Assembly not found: {assemblyName}";
			var types = mod.Types
				.Where(t => string.Equals(t.Namespace.String, ns ?? "", StringComparison.Ordinal))
				.OrderBy(t => t.Name.String)
				.ToList();
			var sb = new StringBuilder();
			sb.AppendLine($"Types in {(string.IsNullOrEmpty(ns) ? "<global>" : ns)} ({types.Count}):");
			foreach (var t in types) {
				var kind = t.IsInterface ? "interface" : t.IsEnum ? "enum" : t.IsValueType ? "struct" : "class";
				var vis = t.IsPublic || t.IsNestedPublic ? "public" : "internal";
				sb.AppendLine($"  [{kind}] {vis} {t.FullName}");
			}
			return sb.ToString();
		}

		string ListMembers(string typeName) {
			var type = FindType(typeName);
			if (type == null) return $"Type not found: {typeName}";
			var sb = new StringBuilder();
			sb.AppendLine($"Members of {type.FullName}:");
			if (type.Fields.Count > 0) {
				sb.AppendLine("\n  --- Fields ---");
				foreach (var f in type.Fields)
					sb.AppendLine($"  {f.FieldType?.FullName} {f.Name}");
			}
			if (type.Properties.Count > 0) {
				sb.AppendLine("\n  --- Properties ---");
				foreach (var p in type.Properties)
					sb.AppendLine($"  {p.PropertySig?.RetType?.FullName} {p.Name} {{ {(p.GetMethod != null ? "get; " : "")}{(p.SetMethod != null ? "set; " : "")}}}");
			}
			if (type.Events.Count > 0) {
				sb.AppendLine("\n  --- Events ---");
				foreach (var e in type.Events)
					sb.AppendLine($"  {e.EventType?.FullName} {e.Name}");
			}
			if (type.Methods.Count > 0) {
				sb.AppendLine("\n  --- Methods ---");
				foreach (var m in type.Methods) {
					var parms = string.Join(", ", m.Parameters
						.Where(p => !p.IsHiddenThisParameter)
						.Select(p => $"{p.Type?.FullName} {p.Name}"));
					sb.AppendLine($"  {m.ReturnType?.FullName} {m.Name}({parms})");
				}
			}
			return sb.ToString();
		}

		string DecompileType(string typeName) {
			var type = FindType(typeName);
			if (type == null) return $"Type not found: {typeName}";
			var output = new StringBuilderDecompilerOutput();
			var ctx = new DecompilationContext();
			Decompiler.Decompile(type, output, ctx);
			return output.ToString();
		}

		string DecompileMethod(string typeName, string methodName) {
			var type = FindType(typeName);
			if (type == null) return $"Type not found: {typeName}";
			var methods = type.Methods.Where(m => m.Name.String.Equals(methodName, StringComparison.OrdinalIgnoreCase)).ToList();
			if (methods.Count == 0) return $"Method not found: {methodName} in {typeName}";
			var sb = new StringBuilder();
			foreach (var method in methods) {
				var output = new StringBuilderDecompilerOutput();
				var ctx = new DecompilationContext();
				Decompiler.Decompile(method, output, ctx);
				sb.AppendLine(output.ToString());
				if (methods.Count > 1) sb.AppendLine("// ---");
			}
			return sb.ToString();
		}

		string Search(string query, string kind) {
			if (string.IsNullOrWhiteSpace(query)) return "Search query is empty.";
			kind = (kind ?? "all").ToLowerInvariant();
			var sb = new StringBuilder();
			int count = 0;
			const int maxResults = 50;

			foreach (var doc in DocumentService.GetDocuments()) {
				var mod = doc.ModuleDef;
				if (mod == null) continue;
				foreach (var type in mod.GetTypes()) {
					if (count >= maxResults) break;
					if ((kind == "all" || kind == "type") && MatchesQuery(type.FullName, query)) {
						sb.AppendLine($"[Type] {type.FullName} in {mod.Name}");
						count++;
					}
					if (kind == "all" || kind == "method") {
						foreach (var m in type.Methods.Where(m => MatchesQuery(m.Name.String, query))) {
							if (count >= maxResults) break;
							sb.AppendLine($"[Method] {type.FullName}.{m.Name} in {mod.Name}");
							count++;
						}
					}
					if (kind == "all" || kind == "field") {
						foreach (var f in type.Fields.Where(f => MatchesQuery(f.Name.String, query))) {
							if (count >= maxResults) break;
							sb.AppendLine($"[Field] {type.FullName}.{f.Name} in {mod.Name}");
							count++;
						}
					}
					if (kind == "all" || kind == "property") {
						foreach (var p in type.Properties.Where(p => MatchesQuery(p.Name.String, query))) {
							if (count >= maxResults) break;
							sb.AppendLine($"[Property] {type.FullName}.{p.Name} in {mod.Name}");
							count++;
						}
					}
					if (kind == "all" || kind == "event") {
						foreach (var e in type.Events.Where(e => MatchesQuery(e.Name.String, query))) {
							if (count >= maxResults) break;
							sb.AppendLine($"[Event] {type.FullName}.{e.Name} in {mod.Name}");
							count++;
						}
					}
				}
				if (count >= maxResults) break;
			}
			if (count == 0) return $"No results found for '{query}' (kind: {kind}).";
			if (count >= maxResults) sb.AppendLine($"\n... (showing first {maxResults} results)");
			return sb.ToString();
		}

		string NavigateTo(string typeName, string? memberName) {
			var type = FindType(typeName);
			if (type == null) return $"Type not found: {typeName}";

			object target = type;
			if (!string.IsNullOrEmpty(memberName)) {
				var method = type.Methods.FirstOrDefault(m => m.Name.String.Equals(memberName, StringComparison.OrdinalIgnoreCase));
				if (method != null) target = method;
				else {
					var field = type.Fields.FirstOrDefault(f => f.Name.String.Equals(memberName, StringComparison.OrdinalIgnoreCase));
					if (field != null) target = field;
					else {
						var prop = type.Properties.FirstOrDefault(p => p.Name.String.Equals(memberName, StringComparison.OrdinalIgnoreCase));
						if (prop != null) target = prop;
						else {
							var evt = type.Events.FirstOrDefault(e => e.Name.String.Equals(memberName, StringComparison.OrdinalIgnoreCase));
							if (evt != null) target = evt;
							else return $"Member not found: {memberName} in {typeName}";
						}
					}
				}
			}

			Application.Current.Dispatcher.Invoke(() => {
				documentTabService.FollowReference(target);
			});

			return memberName != null
				? $"Navigated to {typeName}.{memberName}"
				: $"Navigated to {typeName}";
		}

		string GetTypeHierarchy(string typeName) {
			var type = FindType(typeName);
			if (type == null) return $"Type not found: {typeName}";
			var sb = new StringBuilder();
			sb.AppendLine($"Type: {type.FullName}");
			sb.AppendLine("\n--- Base Types ---");
			var current = type.BaseType?.ResolveTypeDef();
			while (current != null) {
				sb.AppendLine($"  -> {current.FullName}");
				current = current.BaseType?.ResolveTypeDef();
			}
			if (type.Interfaces.Count > 0) {
				sb.AppendLine("\n--- Interfaces ---");
				foreach (var iface in type.Interfaces)
					sb.AppendLine($"  : {iface.Interface?.FullName}");
			}
			if (type.NestedTypes.Count > 0) {
				sb.AppendLine("\n--- Nested Types ---");
				foreach (var nested in type.NestedTypes)
					sb.AppendLine($"  {nested.FullName}");
			}
			return sb.ToString();
		}

		string LoadAssembly(string path) {
			if (string.IsNullOrWhiteSpace(path)) return "Path is empty.";
			if (!File.Exists(path)) return $"File not found: {path}";
			try {
				IDsDocument? doc = null;
				Application.Current.Dispatcher.Invoke(() => {
					var info = DsDocumentInfo.CreateDocument(path);
					doc = DocumentService.TryGetOrCreate(info);
				});
				return doc != null
					? $"Assembly loaded: {doc.ModuleDef?.Assembly?.FullName ?? doc.ModuleDef?.Name ?? path}"
					: $"Failed to load assembly: {path}";
			}
			catch (Exception ex) {
				return $"Error loading assembly: {ex.Message}";
			}
		}

		string GetCurrentDocument() {
			string result = "";
			Application.Current.Dispatcher.Invoke(() => {
				var tab = documentTabService.ActiveTab;
				if (tab == null) {
					result = "No active tab.";
					return;
				}
				var viewer = tab.UIContext as dnSpy.Contracts.Documents.Tabs.DocViewer.IDocumentViewer;
				if (viewer != null) {
					result = viewer.TextView.TextSnapshot.GetText();
				}
				else {
					result = $"Active tab: {tab.Content.Title} (not a text document)";
				}
			});
			return result;
		}

		// ==================== IL Viewing ====================

		string GetILBody(string typeName, string methodName) {
			var type = FindType(typeName);
			if (type == null) return $"Type not found: {typeName}";
			var method = FindMethod(type, methodName);
			if (method == null) return $"Method not found: {methodName} in {typeName}";
			if (method.Body == null) return $"Method {methodName} has no body (abstract or extern).";

			var sb = new StringBuilder();
			sb.AppendLine($"IL Body of {type.FullName}.{method.Name}:");
			sb.AppendLine($"  MaxStack: {method.Body.MaxStack}");
			sb.AppendLine($"  Instructions: {method.Body.Instructions.Count}");

			if (method.Body.Variables.Count > 0) {
				sb.AppendLine("\n--- Local Variables ---");
				for (int i = 0; i < method.Body.Variables.Count; i++)
					sb.AppendLine($"  [{i}] {method.Body.Variables[i].Type?.FullName}");
			}

			sb.AppendLine("\n--- Instructions ---");
			for (int i = 0; i < method.Body.Instructions.Count; i++) {
				var instr = method.Body.Instructions[i];
				sb.AppendLine($"  [{i:D4}] IL_{instr.Offset:X4}: {instr.OpCode.Name} {FormatOperand(instr)}");
			}

			if (method.Body.ExceptionHandlers.Count > 0) {
				sb.AppendLine("\n--- Exception Handlers ---");
				foreach (var eh in method.Body.ExceptionHandlers)
					sb.AppendLine($"  {eh.HandlerType}: Try IL_{eh.TryStart?.Offset:X4}-IL_{eh.TryEnd?.Offset:X4} Handler IL_{eh.HandlerStart?.Offset:X4}-IL_{eh.HandlerEnd?.Offset:X4} {eh.CatchType?.FullName}");
			}

			return sb.ToString();
		}

		// ==================== Code Editing (High-level) ====================

		string ReplaceString(string typeName, string methodName, string oldValue, string newValue) {
			var type = FindType(typeName);
			if (type == null) return $"Type not found: {typeName}";
			var method = FindMethod(type, methodName);
			if (method == null) return $"Method not found: {methodName} in {typeName}";
			if (method.Body == null) return "Method has no body.";

			int count = 0;
			foreach (var instr in method.Body.Instructions) {
				if (instr.OpCode == OpCodes.Ldstr && instr.Operand is string s && s == oldValue) {
					instr.Operand = newValue;
					count++;
				}
			}
			return count > 0
				? $"Replaced {count} occurrence(s) of \"{oldValue}\" with \"{newValue}\" in {type.FullName}.{method.Name}"
				: $"String \"{oldValue}\" not found in {type.FullName}.{method.Name}";
		}

		string ReplaceNumber(string typeName, string methodName, int oldValue, int newValue) {
			var type = FindType(typeName);
			if (type == null) return $"Type not found: {typeName}";
			var method = FindMethod(type, methodName);
			if (method == null) return $"Method not found: {methodName} in {typeName}";
			if (method.Body == null) return "Method has no body.";

			int count = 0;
			foreach (var instr in method.Body.Instructions) {
				if (instr.IsLdcI4() && instr.GetLdcI4Value() == oldValue) {
					instr.OpCode = OpCodes.Ldc_I4;
					instr.Operand = newValue;
					count++;
				}
			}
			return count > 0
				? $"Replaced {count} occurrence(s) of {oldValue} with {newValue} in {type.FullName}.{method.Name}"
				: $"Integer {oldValue} not found in {type.FullName}.{method.Name}";
		}

		string NopInstructions(string typeName, string methodName, string indices) {
			var type = FindType(typeName);
			if (type == null) return $"Type not found: {typeName}";
			var method = FindMethod(type, methodName);
			if (method == null) return $"Method not found: {methodName} in {typeName}";
			if (method.Body == null) return "Method has no body.";

			var indexList = indices.Split(',').Select(s => int.Parse(s.Trim())).ToList();
			int count = 0;
			foreach (var idx in indexList) {
				if (idx >= 0 && idx < method.Body.Instructions.Count) {
					method.Body.Instructions[idx].OpCode = OpCodes.Nop;
					method.Body.Instructions[idx].Operand = null;
					count++;
				}
			}
			return $"NOP'd {count} instruction(s) in {type.FullName}.{method.Name}. Use save_assembly to write changes to disk.";
		}

		string SetMethodReturn(string typeName, string methodName, string returnType, string value) {
			var type = FindType(typeName);
			if (type == null) return $"Type not found: {typeName}";
			var method = FindMethod(type, methodName);
			if (method == null) return $"Method not found: {methodName} in {typeName}";

			var body = new CilBody();

			switch ((returnType ?? "void").ToLowerInvariant()) {
				case "void":
					break;
				case "int":
					body.Instructions.Add(new Instruction(OpCodes.Ldc_I4, int.Parse(value ?? "0")));
					break;
				case "string":
					body.Instructions.Add(new Instruction(OpCodes.Ldstr, value ?? ""));
					break;
				case "bool":
					body.Instructions.Add(new Instruction(OpCodes.Ldc_I4, (value ?? "").ToLowerInvariant() == "true" ? 1 : 0));
					break;
				case "null":
					body.Instructions.Add(new Instruction(OpCodes.Ldnull));
					break;
				case "long":
					body.Instructions.Add(new Instruction(OpCodes.Ldc_I8, long.Parse(value ?? "0")));
					break;
				case "float":
					body.Instructions.Add(new Instruction(OpCodes.Ldc_R4, float.Parse(value ?? "0")));
					break;
				case "double":
					body.Instructions.Add(new Instruction(OpCodes.Ldc_R8, double.Parse(value ?? "0")));
					break;
			}
			body.Instructions.Add(new Instruction(OpCodes.Ret));
			body.MaxStack = 1;
			method.Body = body;

			return $"Method {type.FullName}.{method.Name} now returns {returnType} {value ?? "(nothing)"}. Use save_assembly to write changes.";
		}

		// ==================== Structural Editing ====================

		string AddType(string assemblyName, string ns, string name, string kind, string access) {
			var mod = FindModule(assemblyName);
			if (mod == null) return $"Assembly not found: {assemblyName}";

			kind = string.IsNullOrEmpty(kind) ? "class" : kind.ToLowerInvariant();
			access = string.IsNullOrEmpty(access) ? "public" : access.ToLowerInvariant();
			ns = ns ?? "";

			var attrs = TypeAttributes.AutoLayout | TypeAttributes.AnsiClass;
			attrs |= access == "internal" ? TypeAttributes.NotPublic : TypeAttributes.Public;

			ITypeDefOrRef? baseType;
			switch (kind) {
				case "interface":
					attrs |= TypeAttributes.Interface | TypeAttributes.Abstract;
					baseType = null;
					break;
				case "struct":
					attrs |= TypeAttributes.Sealed | TypeAttributes.SequentialLayout;
					baseType = new TypeRefUser(mod, "System", "ValueType", mod.CorLibTypes.AssemblyRef);
					break;
				case "enum":
					attrs |= TypeAttributes.Sealed;
					baseType = new TypeRefUser(mod, "System", "Enum", mod.CorLibTypes.AssemblyRef);
					break;
				default:
					attrs |= TypeAttributes.Class;
					baseType = mod.CorLibTypes.Object.TypeDefOrRef;
					break;
			}

			var typeDef = new TypeDefUser(ns, name, baseType);
			typeDef.Attributes = attrs;
			mod.Types.Add(typeDef);

			if (kind == "class") {
				var baseCtor = new MemberRefUser(mod, ".ctor",
					MethodSig.CreateInstance(mod.CorLibTypes.Void),
					mod.CorLibTypes.Object.TypeDefOrRef);
				var ctor = new MethodDefUser(".ctor",
					MethodSig.CreateInstance(mod.CorLibTypes.Void),
					MethodImplAttributes.IL | MethodImplAttributes.Managed,
					MethodAttributes.Public | MethodAttributes.HideBySig | MethodAttributes.SpecialName | MethodAttributes.RTSpecialName);
				ctor.Body = new CilBody();
				ctor.Body.Instructions.Add(new Instruction(OpCodes.Ldarg_0));
				ctor.Body.Instructions.Add(new Instruction(OpCodes.Call, baseCtor));
				ctor.Body.Instructions.Add(new Instruction(OpCodes.Ret));
				ctor.Body.MaxStack = 1;
				typeDef.Methods.Add(ctor);
			}

			if (kind == "enum") {
				var valueField = new FieldDefUser("value__",
					new FieldSig(mod.CorLibTypes.Int32),
					FieldAttributes.Public | FieldAttributes.SpecialName | FieldAttributes.RTSpecialName);
				typeDef.Fields.Add(valueField);
			}

			RefreshUI();
			return $"Added {kind} {(string.IsNullOrEmpty(ns) ? "" : ns + ".")}{name} to {mod.Name}. Use save_assembly to write changes.";
		}

		string AddMethod(string typeName, string name, string returnTypeName, string parameters, string access, bool isStatic) {
			var type = FindType(typeName);
			if (type == null) return $"Type not found: {typeName}";
			var mod = type.Module;

			var retType = ResolveTypeSig(mod, string.IsNullOrEmpty(returnTypeName) ? "void" : returnTypeName);

			var paramTypes = new List<TypeSig>();
			var paramNames = new List<string>();
			if (!string.IsNullOrWhiteSpace(parameters)) {
				foreach (var p in parameters.Split(',')) {
					var parts = p.Trim().Split(new[] { ' ' }, 2, StringSplitOptions.RemoveEmptyEntries);
					if (parts.Length >= 2) {
						paramTypes.Add(ResolveTypeSig(mod, parts[0]));
						paramNames.Add(parts[1]);
					}
					else if (parts.Length == 1) {
						paramTypes.Add(ResolveTypeSig(mod, parts[0]));
						paramNames.Add($"p{paramNames.Count}");
					}
				}
			}

			var sig = isStatic
				? MethodSig.CreateStatic(retType, paramTypes.ToArray())
				: MethodSig.CreateInstance(retType, paramTypes.ToArray());

			var attrs = MethodAttributes.HideBySig;
			switch ((access ?? "public").ToLowerInvariant()) {
				case "private": attrs |= MethodAttributes.Private; break;
				case "protected": attrs |= MethodAttributes.Family; break;
				case "internal": attrs |= MethodAttributes.Assembly; break;
				default: attrs |= MethodAttributes.Public; break;
			}
			if (isStatic) attrs |= MethodAttributes.Static;

			var method = new MethodDefUser(name, sig,
				MethodImplAttributes.IL | MethodImplAttributes.Managed, attrs);

			for (int i = 0; i < paramNames.Count; i++)
				method.ParamDefs.Add(new ParamDefUser(paramNames[i], (ushort)(i + 1)));

			method.Body = new CilBody();
			if (retType.FullName != "System.Void")
				method.Body.Instructions.Add(new Instruction(OpCodes.Ldnull));
			method.Body.Instructions.Add(new Instruction(OpCodes.Ret));
			method.Body.MaxStack = 1;

			type.Methods.Add(method);
			RefreshUI();
			return $"Added method {name}({parameters ?? ""}) -> {retType.FullName} to {type.FullName}. Use save_assembly to write changes.";
		}

		string AddField(string typeName, string name, string fieldTypeName, string access, bool isStatic) {
			var type = FindType(typeName);
			if (type == null) return $"Type not found: {typeName}";

			var fieldType = ResolveTypeSig(type.Module, string.IsNullOrEmpty(fieldTypeName) ? "object" : fieldTypeName);

			var attrs = FieldAttributes.PrivateScope;
			switch ((access ?? "private").ToLowerInvariant()) {
				case "public": attrs = FieldAttributes.Public; break;
				case "private": attrs = FieldAttributes.Private; break;
				case "protected": attrs = FieldAttributes.Family; break;
				case "internal": attrs = FieldAttributes.Assembly; break;
			}
			if (isStatic) attrs |= FieldAttributes.Static;

			var field = new FieldDefUser(name, new FieldSig(fieldType), attrs);
			type.Fields.Add(field);
			RefreshUI();
			return $"Added field {fieldType.FullName} {name} to {type.FullName}. Use save_assembly to write changes.";
		}

		string RemoveMember(string typeName, string memberName, string memberKind) {
			var type = FindType(typeName);
			if (type == null) return $"Type not found: {typeName}";

			if (string.IsNullOrEmpty(memberName) || (memberKind ?? "").ToLowerInvariant() == "type") {
				var mod = type.Module;
				if (type.DeclaringType != null)
					type.DeclaringType.NestedTypes.Remove(type);
				else
					mod.Types.Remove(type);
				RefreshUI();
				return $"Removed type {type.FullName}.";
			}

			memberKind = (memberKind ?? "").ToLowerInvariant();

			if (memberKind == "" || memberKind == "method") {
				var method = type.Methods.FirstOrDefault(m => m.Name.String.Equals(memberName, StringComparison.OrdinalIgnoreCase));
				if (method != null) {
					type.Methods.Remove(method);
					RefreshUI();
					return $"Removed method {memberName} from {type.FullName}.";
				}
				if (memberKind == "method") return $"Method not found: {memberName} in {type.FullName}";
			}

			if (memberKind == "" || memberKind == "field") {
				var field = type.Fields.FirstOrDefault(f => f.Name.String.Equals(memberName, StringComparison.OrdinalIgnoreCase));
				if (field != null) {
					type.Fields.Remove(field);
					RefreshUI();
					return $"Removed field {memberName} from {type.FullName}.";
				}
				if (memberKind == "field") return $"Field not found: {memberName} in {type.FullName}";
			}

			if (memberKind == "" || memberKind == "property") {
				var prop = type.Properties.FirstOrDefault(p => p.Name.String.Equals(memberName, StringComparison.OrdinalIgnoreCase));
				if (prop != null) {
					type.Properties.Remove(prop);
					RefreshUI();
					return $"Removed property {memberName} from {type.FullName}.";
				}
				if (memberKind == "property") return $"Property not found: {memberName} in {type.FullName}";
			}

			if (memberKind == "" || memberKind == "event") {
				var evt = type.Events.FirstOrDefault(e => e.Name.String.Equals(memberName, StringComparison.OrdinalIgnoreCase));
				if (evt != null) {
					type.Events.Remove(evt);
					RefreshUI();
					return $"Removed event {memberName} from {type.FullName}.";
				}
				if (memberKind == "event") return $"Event not found: {memberName} in {type.FullName}";
			}

			return $"Member not found: {memberName} in {type.FullName}";
		}

		string Rename(string typeName, string memberName, string newName) {
			if (string.IsNullOrEmpty(newName)) return "New name cannot be empty.";
			var type = FindType(typeName);
			if (type == null) return $"Type not found: {typeName}";

			if (string.IsNullOrEmpty(memberName)) {
				var oldName = type.Name.String;
				type.Name = newName;
				RefreshUI();
				return $"Renamed type {oldName} to {newName}.";
			}

			var method = type.Methods.FirstOrDefault(m => m.Name.String.Equals(memberName, StringComparison.OrdinalIgnoreCase));
			if (method != null) { method.Name = newName; RefreshUI(); return $"Renamed method {memberName} to {newName} in {type.FullName}."; }

			var field = type.Fields.FirstOrDefault(f => f.Name.String.Equals(memberName, StringComparison.OrdinalIgnoreCase));
			if (field != null) { field.Name = newName; RefreshUI(); return $"Renamed field {memberName} to {newName} in {type.FullName}."; }

			var prop = type.Properties.FirstOrDefault(p => p.Name.String.Equals(memberName, StringComparison.OrdinalIgnoreCase));
			if (prop != null) { prop.Name = newName; RefreshUI(); return $"Renamed property {memberName} to {newName} in {type.FullName}."; }

			var evt = type.Events.FirstOrDefault(e => e.Name.String.Equals(memberName, StringComparison.OrdinalIgnoreCase));
			if (evt != null) { evt.Name = newName; RefreshUI(); return $"Renamed event {memberName} to {newName} in {type.FullName}."; }

			return $"Member not found: {memberName} in {type.FullName}";
		}

		// ==================== Advanced IL Editing ====================

		string ReplaceMethodIL(string typeName, string methodName, string instructionsJson, string? localsJson) {
			var type = FindType(typeName);
			if (type == null) return $"Type not found: {typeName}";
			var method = FindMethod(type, methodName);
			if (method == null) return $"Method not found: {methodName} in {typeName}";
			var mod = type.Module;

			JArray instructions;
			try {
				instructions = JArray.Parse(instructionsJson);
			}
			catch (Exception ex) {
				return $"Invalid instructions JSON: {ex.Message}";
			}

			var body = new CilBody();

			if (!string.IsNullOrWhiteSpace(localsJson)) {
				try {
					var locals = JArray.Parse(localsJson!);
					foreach (var localType in locals)
						body.Variables.Add(new Local(ResolveTypeSig(mod, localType.ToString())));
				}
				catch (Exception ex) {
					return $"Invalid locals JSON: {ex.Message}";
				}
			}

			var instrList = new List<Instruction>();
			var branchTargets = new Dictionary<int, int>();

			for (int i = 0; i < instructions.Count; i++) {
				var item = instructions[i] as JObject;
				if (item == null) return $"Instruction at index {i} is not a valid object.";

				var op = (item["op"]?.ToString() ?? "").ToLowerInvariant();
				var operand = item["operand"];

				try {
					var instr = BuildInstruction(mod, method, op, operand, i, branchTargets);
					instrList.Add(instr);
				}
				catch (Exception ex) {
					return $"Error at instruction {i} ({op}): {ex.Message}";
				}
			}

			foreach (var kv in branchTargets) {
				if (kv.Value >= 0 && kv.Value < instrList.Count)
					instrList[kv.Key].Operand = instrList[kv.Value];
				else
					return $"Branch target out of range at instruction {kv.Key}: target index {kv.Value}";
			}

			foreach (var instr in instrList)
				body.Instructions.Add(instr);

			body.MaxStack = 8;
			method.Body = body;

			return $"Replaced IL body of {type.FullName}.{method.Name} with {instrList.Count} instructions. Use save_assembly to write changes.";
		}

		Instruction BuildInstruction(ModuleDef mod, MethodDef method, string op, JToken? operand, int index, Dictionary<int, int> branchTargets) {
			switch (op) {
				case "nop": return new Instruction(OpCodes.Nop);
				case "ret": return new Instruction(OpCodes.Ret);
				case "pop": return new Instruction(OpCodes.Pop);
				case "dup": return new Instruction(OpCodes.Dup);
				case "ldnull": return new Instruction(OpCodes.Ldnull);
				case "throw": return new Instruction(OpCodes.Throw);

				case "ldc.i4": case "ldc.i4.s":
					return new Instruction(OpCodes.Ldc_I4, operand?.Value<int>() ?? 0);
				case "ldc.i4.0": return new Instruction(OpCodes.Ldc_I4_0);
				case "ldc.i4.1": return new Instruction(OpCodes.Ldc_I4_1);
				case "ldc.i4.m1": case "ldc.i4.M1": return new Instruction(OpCodes.Ldc_I4_M1);
				case "ldc.i8":
					return new Instruction(OpCodes.Ldc_I8, operand?.Value<long>() ?? 0L);
				case "ldc.r4":
					return new Instruction(OpCodes.Ldc_R4, operand?.Value<float>() ?? 0f);
				case "ldc.r8":
					return new Instruction(OpCodes.Ldc_R8, operand?.Value<double>() ?? 0.0);
				case "ldstr":
					return new Instruction(OpCodes.Ldstr, operand?.ToString() ?? "");

				case "ldarg.0": return new Instruction(OpCodes.Ldarg_0);
				case "ldarg.1": return new Instruction(OpCodes.Ldarg_1);
				case "ldarg.2": return new Instruction(OpCodes.Ldarg_2);
				case "ldarg.3": return new Instruction(OpCodes.Ldarg_3);

				case "ldloc.0": return new Instruction(OpCodes.Ldloc_0);
				case "ldloc.1": return new Instruction(OpCodes.Ldloc_1);
				case "ldloc.2": return new Instruction(OpCodes.Ldloc_2);
				case "ldloc.3": return new Instruction(OpCodes.Ldloc_3);
				case "stloc.0": return new Instruction(OpCodes.Stloc_0);
				case "stloc.1": return new Instruction(OpCodes.Stloc_1);
				case "stloc.2": return new Instruction(OpCodes.Stloc_2);
				case "stloc.3": return new Instruction(OpCodes.Stloc_3);

				case "add": return new Instruction(OpCodes.Add);
				case "sub": return new Instruction(OpCodes.Sub);
				case "mul": return new Instruction(OpCodes.Mul);
				case "div": return new Instruction(OpCodes.Div);
				case "rem": return new Instruction(OpCodes.Rem);
				case "neg": return new Instruction(OpCodes.Neg);
				case "and": return new Instruction(OpCodes.And);
				case "or": return new Instruction(OpCodes.Or);
				case "xor": return new Instruction(OpCodes.Xor);
				case "not": return new Instruction(OpCodes.Not);

				case "ceq": return new Instruction(OpCodes.Ceq);
				case "cgt": return new Instruction(OpCodes.Cgt);
				case "clt": return new Instruction(OpCodes.Clt);

				case "conv.i4": return new Instruction(OpCodes.Conv_I4);
				case "conv.i8": return new Instruction(OpCodes.Conv_I8);
				case "conv.r4": return new Instruction(OpCodes.Conv_R4);
				case "conv.r8": return new Instruction(OpCodes.Conv_R8);

				case "br": case "br.s": {
					var placeholder = new Instruction(OpCodes.Nop);
					branchTargets[index] = operand?.Value<int>() ?? 0;
					return new Instruction(OpCodes.Br, placeholder);
				}
				case "brfalse": case "brfalse.s": {
					var placeholder = new Instruction(OpCodes.Nop);
					branchTargets[index] = operand?.Value<int>() ?? 0;
					return new Instruction(OpCodes.Brfalse, placeholder);
				}
				case "brtrue": case "brtrue.s": {
					var placeholder = new Instruction(OpCodes.Nop);
					branchTargets[index] = operand?.Value<int>() ?? 0;
					return new Instruction(OpCodes.Brtrue, placeholder);
				}
				case "beq": case "beq.s": {
					var placeholder = new Instruction(OpCodes.Nop);
					branchTargets[index] = operand?.Value<int>() ?? 0;
					return new Instruction(OpCodes.Beq, placeholder);
				}
				case "bne.un": case "bne.un.s": {
					var placeholder = new Instruction(OpCodes.Nop);
					branchTargets[index] = operand?.Value<int>() ?? 0;
					return new Instruction(OpCodes.Bne_Un, placeholder);
				}
				case "bge": case "bge.s": {
					var placeholder = new Instruction(OpCodes.Nop);
					branchTargets[index] = operand?.Value<int>() ?? 0;
					return new Instruction(OpCodes.Bge, placeholder);
				}
				case "bgt": case "bgt.s": {
					var placeholder = new Instruction(OpCodes.Nop);
					branchTargets[index] = operand?.Value<int>() ?? 0;
					return new Instruction(OpCodes.Bgt, placeholder);
				}
				case "ble": case "ble.s": {
					var placeholder = new Instruction(OpCodes.Nop);
					branchTargets[index] = operand?.Value<int>() ?? 0;
					return new Instruction(OpCodes.Ble, placeholder);
				}
				case "blt": case "blt.s": {
					var placeholder = new Instruction(OpCodes.Nop);
					branchTargets[index] = operand?.Value<int>() ?? 0;
					return new Instruction(OpCodes.Blt, placeholder);
				}

				case "call":
					return new Instruction(OpCodes.Call, ResolveMethodOperand(mod, operand?.ToString() ?? ""));
				case "callvirt":
					return new Instruction(OpCodes.Callvirt, ResolveMethodOperand(mod, operand?.ToString() ?? ""));
				case "newobj":
					return new Instruction(OpCodes.Newobj, ResolveMethodOperand(mod, operand?.ToString() ?? ""));

				case "ldfld":
					return new Instruction(OpCodes.Ldfld, ResolveFieldOperand(mod, operand?.ToString() ?? ""));
				case "stfld":
					return new Instruction(OpCodes.Stfld, ResolveFieldOperand(mod, operand?.ToString() ?? ""));
				case "ldsfld":
					return new Instruction(OpCodes.Ldsfld, ResolveFieldOperand(mod, operand?.ToString() ?? ""));
				case "stsfld":
					return new Instruction(OpCodes.Stsfld, ResolveFieldOperand(mod, operand?.ToString() ?? ""));

				case "box":
					return new Instruction(OpCodes.Box, ResolveTypeRef(mod, operand?.ToString() ?? ""));
				case "unbox.any":
					return new Instruction(OpCodes.Unbox_Any, ResolveTypeRef(mod, operand?.ToString() ?? ""));
				case "castclass":
					return new Instruction(OpCodes.Castclass, ResolveTypeRef(mod, operand?.ToString() ?? ""));
				case "isinst":
					return new Instruction(OpCodes.Isinst, ResolveTypeRef(mod, operand?.ToString() ?? ""));
				case "newarr":
					return new Instruction(OpCodes.Newarr, ResolveTypeRef(mod, operand?.ToString() ?? ""));
				case "ldlen": return new Instruction(OpCodes.Ldlen);
				case "ldelem.ref": return new Instruction(OpCodes.Ldelem_Ref);
				case "stelem.ref": return new Instruction(OpCodes.Stelem_Ref);

				default:
					throw new Exception($"Unsupported opcode: {op}");
			}
		}

		// ==================== Build / Save ====================

		string SaveAssembly(string assemblyName, string outputPath) {
			var mod = FindModule(assemblyName);
			if (mod == null) return $"Assembly not found: {assemblyName}";

			if (string.IsNullOrWhiteSpace(outputPath)) {
				if (string.IsNullOrWhiteSpace(mod.Location))
					return "No output path specified and assembly has no file location.";
				var ext = Path.GetExtension(mod.Location);
				outputPath = Path.Combine(
					Path.GetDirectoryName(mod.Location)!,
					Path.GetFileNameWithoutExtension(mod.Location) + "_modified" + ext);
			}

			try {
				ProtectOutput(outputPath);
				var dir = Path.GetDirectoryName(outputPath);
				if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
					Directory.CreateDirectory(dir);

				if (mod is ModuleDefMD modMD && !modMD.IsILOnly) {
					var options = new NativeModuleWriterOptions(modMD, false);
					modMD.NativeWrite(outputPath, options);
				}
				else {
					var options = new ModuleWriterOptions(mod);
					mod.Write(outputPath, options);
				}

				var size = new FileInfo(outputPath).Length;
				return $"Assembly saved: {outputPath} ({size:N0} bytes)";
			}
			catch (Exception ex) {
				return $"Error saving assembly: {ex.Message}";
			}
		}

		string CreateAssembly(string name, string outputPath, string kind, string ns) {
			if (string.IsNullOrWhiteSpace(name)) return "Assembly name is required.";
			if (string.IsNullOrWhiteSpace(outputPath)) return "Output path is required.";

			kind = string.IsNullOrEmpty(kind) ? "dll" : kind.ToLowerInvariant();
			var moduleKind = kind == "exe" ? ModuleKind.Console : ModuleKind.Dll;
			ns = string.IsNullOrEmpty(ns) ? name : ns;

			var mod = new ModuleDefUser(name + (moduleKind == ModuleKind.Dll ? ".dll" : ".exe"));
			mod.Kind = moduleKind;
			var asm = new AssemblyDefUser(name, new Version(1, 0, 0, 0));
			asm.Modules.Add(mod);

			if (moduleKind == ModuleKind.Console) {
				var mainType = new TypeDefUser(ns, "Program", mod.CorLibTypes.Object.TypeDefOrRef);
				mainType.Attributes = TypeAttributes.Public | TypeAttributes.Class | TypeAttributes.AutoLayout | TypeAttributes.AnsiClass;
				mod.Types.Add(mainType);

				var mainMethod = new MethodDefUser("Main",
					MethodSig.CreateStatic(mod.CorLibTypes.Void, new SZArraySig(mod.CorLibTypes.String)),
					MethodImplAttributes.IL | MethodImplAttributes.Managed,
					MethodAttributes.Public | MethodAttributes.Static | MethodAttributes.HideBySig);
				mainMethod.ParamDefs.Add(new ParamDefUser("args", 1));
				mainMethod.Body = new CilBody();
				mainMethod.Body.Instructions.Add(new Instruction(OpCodes.Ret));
				mainMethod.Body.MaxStack = 0;
				mainType.Methods.Add(mainMethod);

				mod.EntryPoint = mainMethod;
			}

			try {
				ProtectOutput(outputPath);
				var dir = Path.GetDirectoryName(outputPath);
				if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
					Directory.CreateDirectory(dir);

				var options = new ModuleWriterOptions(mod);
				mod.Write(outputPath, options);

				IDsDocument? doc = null;
				Application.Current.Dispatcher.Invoke(() => {
					var info = DsDocumentInfo.CreateDocument(outputPath);
					doc = DocumentService.TryGetOrCreate(info);
				});

				var size = new FileInfo(outputPath).Length;
				return $"Assembly created: {outputPath} ({size:N0} bytes)" +
					   (doc != null ? " and loaded into dnSpy." : "");
			}
			catch (Exception ex) {
				return $"Error creating assembly: {ex.Message}";
			}
		}

		// ==================== Helpers ====================

		MethodDef? FindMethod(TypeDef type, string methodName) {
			if (string.IsNullOrWhiteSpace(methodName)) return null;
			return type.Methods.FirstOrDefault(m => m.Name.String.Equals(methodName, StringComparison.OrdinalIgnoreCase))
				?? type.Methods.FirstOrDefault(m => m.Name.String.IndexOf(methodName, StringComparison.OrdinalIgnoreCase) >= 0);
		}

		ModuleDef? FindModule(string name) {
			if (string.IsNullOrWhiteSpace(name)) return null;
			foreach (var doc in DocumentService.GetDocuments()) {
				var mod = doc.ModuleDef;
				if (mod == null) continue;
				if (mod.Assembly != null && mod.Assembly.Name.String.IndexOf(name, StringComparison.OrdinalIgnoreCase) >= 0)
					return mod;
				if (mod.Name.String.IndexOf(name, StringComparison.OrdinalIgnoreCase) >= 0)
					return mod;
			}
			return null;
		}

		TypeDef? FindType(string fullName) {
			if (string.IsNullOrWhiteSpace(fullName)) return null;
			foreach (var doc in DocumentService.GetDocuments()) {
				var mod = doc.ModuleDef;
				if (mod == null) continue;
				foreach (var type in mod.GetTypes()) {
					if (type.FullName.Equals(fullName, StringComparison.OrdinalIgnoreCase))
						return type;
				}
			}
			foreach (var doc in DocumentService.GetDocuments()) {
				var mod = doc.ModuleDef;
				if (mod == null) continue;
				foreach (var type in mod.GetTypes()) {
					if (type.FullName.IndexOf(fullName, StringComparison.OrdinalIgnoreCase) >= 0)
						return type;
				}
			}
			return null;
		}

		TypeSig ResolveTypeSig(ModuleDef mod, string typeName) {
			switch (typeName.ToLowerInvariant()) {
				case "void": return mod.CorLibTypes.Void;
				case "bool": case "boolean": case "system.boolean": return mod.CorLibTypes.Boolean;
				case "byte": case "system.byte": return mod.CorLibTypes.Byte;
				case "sbyte": case "system.sbyte": return mod.CorLibTypes.SByte;
				case "short": case "int16": case "system.int16": return mod.CorLibTypes.Int16;
				case "ushort": case "uint16": case "system.uint16": return mod.CorLibTypes.UInt16;
				case "int": case "int32": case "system.int32": return mod.CorLibTypes.Int32;
				case "uint": case "uint32": case "system.uint32": return mod.CorLibTypes.UInt32;
				case "long": case "int64": case "system.int64": return mod.CorLibTypes.Int64;
				case "ulong": case "uint64": case "system.uint64": return mod.CorLibTypes.UInt64;
				case "float": case "single": case "system.single": return mod.CorLibTypes.Single;
				case "double": case "system.double": return mod.CorLibTypes.Double;
				case "string": case "system.string": return mod.CorLibTypes.String;
				case "object": case "system.object": return mod.CorLibTypes.Object;
				case "char": case "system.char": return mod.CorLibTypes.Char;
				case "intptr": case "system.intptr": return mod.CorLibTypes.IntPtr;
				default:
					var typeDef = FindType(typeName);
					if (typeDef != null)
						return typeDef.ToTypeSig();
					return mod.CorLibTypes.Object;
			}
		}

		ITypeDefOrRef ResolveTypeRef(ModuleDef mod, string fullName) {
			var typeDef = FindType(fullName);
			if (typeDef != null) return typeDef;

			var sig = ResolveTypeSig(mod, fullName);
			if (sig.ToTypeDefOrRef() != null) return sig.ToTypeDefOrRef();

			var lastDot = fullName.LastIndexOf('.');
			var ns = lastDot >= 0 ? fullName.Substring(0, lastDot) : "";
			var name = lastDot >= 0 ? fullName.Substring(lastDot + 1) : fullName;
			return new TypeRefUser(mod, ns, name, mod.CorLibTypes.AssemblyRef);
		}

		IMethod ResolveMethodOperand(ModuleDef mod, string operand) {
			var colonIdx = operand.IndexOf("::", StringComparison.Ordinal);
			if (colonIdx < 0)
				throw new Exception($"Invalid method format: '{operand}'. Use 'TypeName::MethodName' or 'TypeName::MethodName(ParamType1,ParamType2)'.");

			var typeNamePart = operand.Substring(0, colonIdx).Trim();
			var methodPart = operand.Substring(colonIdx + 2).Trim();

			string methodName;
			string[]? paramTypeNames = null;
			var parenIdx = methodPart.IndexOf('(');
			if (parenIdx >= 0) {
				methodName = methodPart.Substring(0, parenIdx);
				var paramsStr = methodPart.Substring(parenIdx + 1).TrimEnd(')');
				paramTypeNames = string.IsNullOrWhiteSpace(paramsStr)
					? Array.Empty<string>()
					: paramsStr.Split(',').Select(s => s.Trim()).ToArray();
			}
			else {
				methodName = methodPart;
			}

			var typeDef = FindType(typeNamePart);
			if (typeDef != null) {
				foreach (var m in typeDef.Methods) {
					if (!m.Name.String.Equals(methodName, StringComparison.OrdinalIgnoreCase)) continue;
					if (paramTypeNames != null) {
						var mParams = m.Parameters.Where(p => !p.IsHiddenThisParameter).ToList();
						if (mParams.Count != paramTypeNames.Length) continue;
						bool match = true;
						for (int j = 0; j < mParams.Count; j++) {
							var pFullName = mParams[j].Type?.FullName ?? "";
							if (!pFullName.Equals(paramTypeNames[j], StringComparison.OrdinalIgnoreCase) &&
								!pFullName.EndsWith("." + paramTypeNames[j], StringComparison.OrdinalIgnoreCase))
							{
								match = false;
								break;
							}
						}
						if (!match) continue;
					}
					return m;
				}
			}

			var typeRef = ResolveTypeRef(mod, typeNamePart);
			var retType = mod.CorLibTypes.Void;
			var pSigs = paramTypeNames?.Select(p => ResolveTypeSig(mod, p)).ToArray() ?? Array.Empty<TypeSig>();

			var memberSig = typeDef != null && !typeDef.IsValueType
				? MethodSig.CreateInstance(retType, pSigs)
				: MethodSig.CreateStatic(retType, pSigs);

			return new MemberRefUser(mod, methodName, memberSig, typeRef);
		}

		IField ResolveFieldOperand(ModuleDef mod, string operand) {
			var colonIdx = operand.IndexOf("::", StringComparison.Ordinal);
			if (colonIdx < 0)
				throw new Exception($"Invalid field format: '{operand}'. Use 'TypeName::FieldName'.");

			var typeNamePart = operand.Substring(0, colonIdx).Trim();
			var fieldName = operand.Substring(colonIdx + 2).Trim();

			var typeDef = FindType(typeNamePart);
			if (typeDef != null) {
				var field = typeDef.Fields.FirstOrDefault(f => f.Name.String.Equals(fieldName, StringComparison.OrdinalIgnoreCase));
				if (field != null) return field;
			}

			var typeRef = ResolveTypeRef(mod, typeNamePart);
			var fieldSig = new FieldSig(mod.CorLibTypes.Object);
			return new MemberRefUser(mod, fieldName, fieldSig, typeRef);
		}

		void RefreshUI() {
			Application.Current.Dispatcher.BeginInvoke(new Action(() => {
				try {
					var node = documentTabService.ActiveTab?.Content?.Nodes?.FirstOrDefault()?.GetDocumentNode();
					if (node != null)
						documentTabService.RefreshModifiedDocument(node.Document);
				}
				catch { }
			}));
		}

		static string FormatOperand(Instruction instr) {
			if (instr.Operand == null) return "";
			if (instr.Operand is string s) return $"\"{s}\"";
			if (instr.Operand is Instruction target) return $"IL_{target.Offset:X4}";
			if (instr.Operand is Instruction[] targets) return string.Join(", ", targets.Select(t => $"IL_{t.Offset:X4}"));
			if (instr.Operand is IMethod m) return m.FullName;
			if (instr.Operand is IField f) return f.FullName;
			if (instr.Operand is ITypeDefOrRef t) return t.FullName;
			return instr.Operand.ToString() ?? "";
		}

		static bool MatchesQuery(string value, string query) =>
			value.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0;

		static JObject MakeTool(string name, string description, JObject properties) {
			var required = new JArray();
			foreach (var prop in properties.Properties())
				required.Add(prop.Name);
			return new JObject {
				["name"] = name,
				["description"] = description,
				["inputSchema"] = new JObject {
					["type"] = "object",
					["properties"] = properties,
					["required"] = required
				}
			};
		}

		static JObject MakeToolWithOptional(string name, string description, JObject required, JObject optional) {
			var allProps = new JObject();
			var requiredArr = new JArray();
			foreach (var prop in required.Properties()) {
				allProps[prop.Name] = prop.Value;
				requiredArr.Add(prop.Name);
			}
			foreach (var prop in optional.Properties())
				allProps[prop.Name] = prop.Value;
			return new JObject {
				["name"] = name,
				["description"] = description,
				["inputSchema"] = new JObject {
					["type"] = "object",
					["properties"] = allProps,
					["required"] = requiredArr
				}
			};
		}

		static JObject MakeParam(string type, string description) =>
			new JObject { ["type"] = type, ["description"] = description };

		static JObject Ok(string text) => new JObject {
			["content"] = new JArray {
				new JObject { ["type"] = "text", ["text"] = text }
			}
		};

		static JObject Error(string text) => new JObject {
			["content"] = new JArray {
				new JObject { ["type"] = "text", ["text"] = text }
			},
			["isError"] = true
		};
	}

	static class JObjectExtensions {
		public static string Str(this JObject obj, string key) =>
			obj[key]?.ToString() ?? "";

		public static int Int(this JObject obj, string key) =>
			obj[key]?.Value<int>() ?? 0;

		public static bool Bool(this JObject obj, string key) =>
			obj[key]?.Value<bool>() ?? false;
	}
}
