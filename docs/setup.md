# From source to the first connection

## Windows prerequisites

Use a **separate** dnSpy 6.6.0 x64 Windows .NET installation for evaluation. The project builds against the archived dnSpy 6.1.8 contracts. The modern host build is the one to install. The .NET Framework build is also used by the catalog test. Other versions may have incompatible menu, editor or composition APIs.

Install Git, Windows PowerShell 5.1, a current .NET SDK with Windows desktop build support and the .NET Framework 4.8 Developer Pack. Allow GitHub and NuGet downloads. Keep the checkout path short.

## Build

Run these commands in Windows PowerShell.

```powershell
git clone https://github.com/AdiKhanOfficial/dnSpy-Live-MCP.git
Set-Location dnSpy-Live-MCP
.\scripts\build.ps1
.\scripts\catalog.ps1
dotnet build .\examples\Cart.csproj -c Release
```

The script clones [dnSpy at v6.1.8](https://github.com/dnSpy/dnSpy/tree/2b6dcfaf602fb8ca6462b8b6237fdfc0c74ad994) into a dedicated ignored directory, checks its commit and copies the extension under its Extensions folder. This supplies the shared props, signing inputs and contracts missing from a standalone csproj build. Edit files under `src`, never inside the build cache. Use a fresh checkout after deleting or renaming source files.

## Install

1. Close dnSpy. Back up any existing extension and dependencies. Use a disposable host folder for a first run.
2. Copy the contents of `artifacts/bin/` into the **bin** directory alongside the other extension DLLs in your dnSpy distribution. The parent directory contains dnSpy.exe.
3. Check for **dnSpy.Extension.MCP.x.dll**, **dnSpy.Extension.MCP.x.deps.json** and **Newtonsoft.Json.dll**. If a different version of the JSON library is already in use, test in a separate host folder before replacing it. The Windows .NET host must provide System.Security.Cryptography.ProtectedData.
4. Start dnSpy. Choose **View → MCP Server Panel** or press **Ctrl+Alt+M**.
5. Leave **Read only** selected. Choose an unused port, normally 3100, and click **Start**.

```powershell
Invoke-RestMethod http://localhost:3100/health
```

A running status confirms the HTTP listener. It does not prove a client has authenticated. The main endpoint requires a private URL.

## Connect an MCP client

Click the copy icon beside the masked local address. For a client running on this PC, select **HTTP + SSE** if it offers a transport picker. This server implements the legacy HTTP/SSE transport and advertises protocol version 2024-11-05. A client that only supports Streamable HTTP or stdio needs a compatible adapter. No separate bearer header is used.

**Copy config** generates the following shape with a real key. It prefers the tunnel while one is available. Use the individual copy buttons to force a particular address. Some clients use a URL field instead of JSON.

```json
{
  "mcpServers": {
    "dnspy": {
      "url": "http://localhost:3100/sse/REPLACE_WITH_PRIVATE_KEY"
    }
  }
}
```

Treat the complete URL as a password. Use the copied address directly, with no trailing slash. Do not paste it into an issue, screenshot, command history or public repo. After connecting, ask the client to list loaded assemblies. Check the client count and activity panel.

## Remote access with ngrok

A cloud client cannot reach your PC through its own localhost. A tunnel is optional and exposes the endpoint to the internet.

1. Install the [official ngrok agent](https://ngrok.com/download) on Windows. Put ngrok.exe on PATH or beside the dnSpy executable. Restart dnSpy after changing PATH.
2. Obtain your own [agent authtoken](https://dashboard.ngrok.com/get-started/your-authtoken). Start the local MCP server first.
3. In **ngrok tunnel**, enter the token and click **Connect**. The public source passes it in the child process environment. The panel keeps it in memory. If your agent is already configured, try leaving the field empty.
4. Wait for **Connected**. The panel discovers the matching HTTPS tunnel through the agent API on 127.0.0.1 port 4040. Click **Copy tunnel URL + key**.
5. In a client that supports custom remote SSE servers, add a server named dnSpy Live MCP and paste the full HTTPS URL into its server URL field. For ChatGPT, use a custom app if available to your account. Choose no additional authentication only when the private URL is present. If the client requires OAuth, this implementation does not provide it.
6. Confirm the expected connection and try a read-only call. **Disconnect** stops the managed tunnel. **Stop** shuts down the local server and managed tunnel. Hiding the panel leaves both active.

For a manually managed tunnel, run the following with a configured ngrok agent and replace 3100 in both places if necessary.

```powershell
ngrok http http://localhost:3100 --host-header=localhost:3100 --inspect=false
```

Append the complete private path from the local URL to the public HTTPS origin. Confirm that the SSE endpoint event points to the public HTTPS host. Stop a manually launched agent separately. An agent token authorizes ngrok, while the URL key authorizes access to dnSpy.

## Troubleshooting

| Symptom | Check |
|---|---|
| Panel missing | Check the bin directory, DLL dependencies and host version. Remove duplicate extension copies and restart. |
| Listener fails | Check for a port conflict or Windows HTTP listener restrictions. Try an unused local port. |
| 401 | Copy the current full URL. A bare /sse, old key or trailing slash fails. |
| 403 | Browser-origin requests are rejected. Use a compatible MCP client with a server-side connection. |
| 404 | Check the domain, tunnel state and /sse/ path. |
| 400 on /message | Reconnect from the SSE URL. Do not reuse an expired session endpoint. |
| Tunnel not found | Check ngrok.exe discovery, token, agent API port, port mapping and other running agents. |
| Client connected but edits blocked | Inspect permission mode and Pause calls. Check dnSpy for a pending local prompt. |
| Tool timeout | Retry on a smaller module. Timeouts cover queued operations and cooperative scans. They cannot interrupt every synchronous editor action. |

## Uninstall

Stop the server and close dnSpy. Remove the two extension-specific files, restore your prior dependencies and remove any agent you independently installed if no longer needed. The encrypted key file is at `%LOCALAPPDATA%\dnSpy\mcp-url-v1.bin`. Remove it only when all instances are closed if you want to discard the saved key.
