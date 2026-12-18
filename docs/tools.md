# Tool reference

Generated from the compiled extension by [catalog.ps1](../scripts/catalog.ps1). Names are case-sensitive. Required arguments are bold. Types follow the JSON schema. An empty argument list means use an empty object.

**Write** means blocked under Read only. **Read/UI** can still navigate or change the active tab. Screen capture requires consent except in Auto approve all.

Every schema also accepts an optional `ui` object. The relevant navigation calls can use `followAI`, `activateWindow`, `openTab`, `expandTree`, `highlight`, `highlightColor` and `highlightDurationMs`. Support varies by call.

| Tool | Access | Arguments | Purpose |
|---|---|---|---|
| `list_assemblies` | Read/UI |  | List all assemblies currently loaded in dnSpy |
| `get_assembly_info` | Read/UI | **`assemblyName` string** | Get detailed information about a loaded assembly (version, references, attributes) |
| `list_namespaces` | Read/UI | **`assemblyName` string** | List all namespaces in an assembly |
| `list_types` | Read/UI | **`assemblyName` string**, **`namespace` string** | List all types in a namespace of an assembly |
| `list_members` | Read/UI | **`typeName` string** | List all members (methods, fields, properties, events) of a type |
| `decompile_type` | Read/UI | **`typeName` string** | Decompile a type to C# source code |
| `decompile_method` | Read/UI | **`typeName` string**, **`methodName` string** | Decompile a specific method to C# source code |
| `search` | Read/UI | **`query` string**, **`kind` string** | Search for types, methods, fields, properties across all loaded assemblies |
| `navigate_to` | Read/UI | **`typeName` string**, **`memberName` string** | Navigate dnSpy UI to show a specific type or method (user will see it) |
| `get_type_hierarchy` | Read/UI | **`typeName` string** | Get inheritance hierarchy (base types and interfaces) for a type |
| `load_assembly` | Write | **`path` string** | Load a .NET assembly file into dnSpy |
| `get_current_document` | Read/UI |  | Get the decompiled source code currently displayed in the active dnSpy tab |
| `get_il_body` | Read/UI | **`typeName` string**, **`methodName` string** | Get the IL instructions of a method (needed before editing IL) |
| `replace_string` | Write | **`typeName` string**, **`methodName` string**, **`oldValue` string**, **`newValue` string** | Replace a string literal value in a method body |
| `replace_number` | Write | **`typeName` string**, **`methodName` string**, **`oldValue` integer**, **`newValue` integer** | Replace a numeric constant (int) in a method body |
| `nop_instructions` | Write | **`typeName` string**, **`methodName` string**, **`indices` string** | NOP out (remove) IL instructions at specified indices. Use get_il_body first to see indices. |
| `set_method_return` | Write | **`typeName` string**, **`methodName` string**, **`returnType` string**, **`value` string** | Override a method to always return a constant value (clears existing body) |
| `add_type` | Write | **`assemblyName` string**, **`name` string**, `namespace` string, `kind` string, `access` string | Add a new type (class/struct/interface/enum) to an assembly |
| `add_method` | Write | **`typeName` string**, **`name` string**, `returnType` string, `parameters` string, `access` string, `isStatic` boolean | Add a new method to a type (created with an empty/default body) |
| `add_field` | Write | **`typeName` string**, **`name` string**, **`fieldType` string**, `access` string, `isStatic` boolean | Add a new field to a type |
| `remove_member` | Write | **`typeName` string**, **`memberName` string**, **`memberKind` string** | Remove a type, method, field, property, or event |
| `rename` | Write | **`typeName` string**, **`memberName` string**, **`newName` string** | Rename a type, method, field, property, or event |
| `replace_method_il` | Write | **`typeName` string**, **`methodName` string**, **`instructions` string**, `locals` string | Replace the entire IL body of a method with new instructions. Use get_il_body first. |
| `save_assembly` | Write | **`assemblyName` string**, **`outputPath` string** | Save a modified assembly to disk as .exe or .dll |
| `create_assembly` | Write | **`name` string**, **`outputPath` string**, `kind` string, `namespace` string | Create a brand new .NET assembly and save it to disk |
| `focus_window` | Read/UI |  | focus window |
| `expand_tree` | Read/UI | **`typeName` string**, `methodName` string | expand tree |
| `select_node` | Read/UI | **`typeName` string**, `methodName` string | select node |
| `scroll_to_line` | Read/UI | **`line` integer**, `column` integer, `length` integer | scroll to line (1-based line and column, default whole line) |
| `highlight_code` | Read/UI | **`line` integer**, `column` integer, `length` integer | highlight code (1-based line and column, default whole line) |
| `select_text` | Read/UI | **`line` integer**, `column` integer, `length` integer | select text (1-based line and column, default whole line) |
| `open_tab` | Read/UI | **`typeName` string**, `methodName` string | open tab |
| `close_tab` | Read/UI |  | close tab |
| `list_tabs` | Read/UI |  | list tabs |
| `get_selection` | Read/UI |  | get selection |
| `capture_window` | Read/UI |  | Capture main dnSpy window with local consent |
| `refresh_document` | Read/UI |  | refresh document |
| `open_edit_method` | Write | **`typeName` string**, **`methodName` string** | open edit method |
| `open_edit_class` | Write | **`typeName` string** | open edit class |
| `get_editor_text` | Read/UI |  | get editor text |
| `set_editor_text` | Write | **`text` string** | set editor text in active dnSpy edit dialog |
| `compile` | Write |  | compile |
| `get_errors` | Read/UI |  | get errors |
| `preview_diff` | Read/UI | **`text` string** | preview diff in active dnSpy edit dialog |
| `undo` | Write |  | undo via native dnSpy history only |
| `redo` | Write |  | redo via native dnSpy history only |
| `create_backup` | Write | **`assemblyName` string** | create backup |
| `restore_backup` | Write | **`path` string**, **`outputPath` string** | Restore .bak to a new file |
| `find_references` | Read/UI | **`typeName` string**, **`methodName` string** | find references |
| `find_callers` | Read/UI | **`typeName` string**, **`methodName` string** | find callers |
| `find_callees` | Read/UI | **`typeName` string**, **`methodName` string** | find callees |
| `get_call_graph` | Read/UI | **`typeName` string**, **`methodName` string** | get call graph |
| `search_strings` | Read/UI | **`query` string** | search strings |
| `export_project` | Write | **`assemblyName` string** | export project |
| `get_resources` | Read/UI | **`assemblyName` string** | get resources |

## Reading the results

- For method overloads verify the declaring type and signature. Some legacy tools match the first name or partial match. Use a separate copy and avoid ambiguous edits.
- Caller and callee searches scan loaded IL. The graph lists direct edges only. Dynamic calls and reflection can be missing. Results are capped at 500 rows.
- Line and column numbers start at 1. The active tab must have a text viewer.
- Native dialogs open asynchronously. Wait for the editor, check diagnostics and verify the output before saving. Native history does not cover every direct assembly edit.
- The preview compares lines at matching positions. Inserting a line may show many changes.
- To inspect the complete schema, request tools/list in an authenticated SSE session.
