# Follow a call through a .NET assembly

Build [Cart.cs](../examples/Cart.cs) using the [setup guide](setup.md). Open `examples/bin/Release/netstandard2.0/Cart.dll` in dnSpy. Keep the host in **Read only** and select **Live · Follow AI**.

## A five-minute walkthrough

| Ask your assistant | Expected result |
|---|---|
| “List loaded assemblies and find Cart.” | `list_assemblies` includes Cart. |
| “Open LiveDemo.Cart.Total in a new tab.” | `open_tab` requests navigation to the method in dnSpy. |
| “Who calls Total?” | `find_callers` identifies Sample. |
| “Explain the expression I selected.” | Select the multiplication first. `get_selection` reads the active viewer selection. |
| “What does Sample return, and why?” | It calls Total with 12.50 and 3, giving 37.50. |
| “Show the IL for Total.” | `get_il_body` shows the instructions for the decimal multiplication. |

If the client asks for structured arguments, these are **tools/call params**, not entire HTTP requests.

```json
{
  "name": "open_tab",
  "arguments": {
    "typeName": "LiveDemo.Cart",
    "methodName": "Total",
    "ui": { "activateWindow": true, "expandTree": true, "highlight": true }
  }
}
```

```json
{
  "name": "find_callers",
  "arguments": { "typeName": "LiveDemo.Cart", "methodName": "Total" }
}
```

## Review a change

Use a disposable copy of Cart.dll. Switch to **Ask before edits**. Ask the assistant to open the method editor for Total, read the whole editor buffer, propose a change that rejects a negative quantity, and wait for your review. Inspect the preview before applying any text. Compile, inspect diagnostics, reopen the method and verify the result. Save under a **new filename**. Native editor commands depend on the host version and installed components. This path needs further end-to-end testing.

A backup copies the original file on disk, not unsaved in-memory changes. Undo and Redo use dnSpy's native history. A direct IL edit may have no native history entry. Re-sign and test any modified assembly as appropriate for your own build.

## Permissions

| Policy | Read and navigate | Write or load | Screenshot |
|---|---|---|---|
| Read only (default) | Automatic | Blocked | Ask |
| Ask before edits | Automatic | Ask | Ask |
| Ask every time | Ask | Ask | Ask |
| Auto approve all | Automatic | Automatic | Automatic |

Policies apply to **all connected clients**. They govern MCP tool calls, not manual work in dnSpy. Read only still permits source inspection and tab navigation. Loading a file is a write-class action. Overwriting an existing output also asks for confirmation unless Auto approve all is enabled. Stop resets permissions to Read only. A mode change requests cancellation of pending work.

## Panel controls

- **Live · Follow AI** follows supported operations into the current code. **Silent** suppresses implicit following. Explicit navigation commands still move the UI.
- **Pause calls** blocks new calls. **Cancel** signals pending and cooperative work. Check whether an in-progress change completed before retrying.
- **Timeout** accepts 5–600 seconds. Default 60. Some synchronous UI actions can continue past that interval.
- **Ctrl+F** in the panel filters time, level, event and duration. Escape clears the filter. History keeps up to 500 entries. The duration column is populated for timed operations.
- **Rotate URL key** replaces the shared key and disconnects clients. Auto rotation can be Off, Hourly, Daily or Weekly. Update each client after rotation.
- Closing the panel does not stop access. Use **Stop** or exit dnSpy.

See the [complete tool catalog](tools.md) and [security notes](../SECURITY.md).
