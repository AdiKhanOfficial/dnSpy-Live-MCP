![dnSpy Live MCP. Follow your AI assistant inside dnSpy.](assets/banner.svg)

# dnSpy Live MCP

[![Windows build](https://github.com/AdiKhanOfficial/dnSpy-Live-MCP/actions/workflows/build.yml/badge.svg)](https://github.com/AdiKhanOfficial/dnSpy-Live-MCP/actions/workflows/build.yml)
[![Tools](https://img.shields.io/badge/MCP_tools-55-007ACC)](docs/tools.md)
[![License](https://img.shields.io/badge/License-GPLv3-blue)](LICENSE)
[![Release](https://img.shields.io/github/v/release/AdiKhanOfficial/dnSpy-Live-MCP)](https://github.com/AdiKhanOfficial/dnSpy-Live-MCP/releases/latest)

Select a line in dnSpy and ask **“Who calls this method?”** Your MCP client can read the selection, look up callers and open the relevant code in the same window. Follow the activity in a dockable panel and decide which actions need your approval.

**[Build and install](docs/setup.md) · [Try the sample](docs/usage.md) · [All 55 tools](docs/tools.md) · [Security](SECURITY.md)**

![Rendered MCP panel with simulated activity for the Cart sample](assets/panel.gif)

*Preview of the WPF panel with illustrative activity. No live credentials or customer code.*

## What you can do

| Workflow | Start with |
|---|---|
| Explore an unfamiliar .NET assembly | List namespaces, types, members, resources and inheritance. |
| Follow a call | Find callers, follow direct call edges, open tabs and highlight a source span. |
| Work from the current view | Read a selection or active document. A screenshot can be requested under your chosen policy. |
| Review a proposed change | Inspect the editor buffer, compare the proposed text and check compiler diagnostics. |
| Manage a session | Filter activity with Ctrl+F, pause requests, rotate the URL or close the panel while the connection stays active. |

## Quick start

**[Download v1.0.0 for Windows x64](https://github.com/AdiKhanOfficial/dnSpy-Live-MCP/releases/download/v1.0.0/dnSpy-Live-MCP-v1.0.0-windows-x64.zip)** · [Release notes and SHA-256](https://github.com/AdiKhanOfficial/dnSpy-Live-MCP/releases/tag/v1.0.0)

Extract the ZIP and follow INSTALL.md. Copy the contents of the extracted bin folder into the host bin folder with dnSpy closed. Start dnSpy and press **Ctrl+Alt+M**. The optional ngrok agent is separate.

### Build from source
 Use a clean Windows x64 dnSpy installation, Windows PowerShell, Git, the .NET SDK and the .NET Framework 4.8 Developer Pack. See [prerequisites and version notes](docs/setup.md).

```powershell
git clone https://github.com/AdiKhanOfficial/dnSpy-Live-MCP.git
Set-Location dnSpy-Live-MCP
.\scripts\build.ps1
.\scripts\catalog.ps1
dotnet build examples/Cart.csproj -c Release
```

1. Close dnSpy. Copy the contents of **artifacts/bin** to the **bin** folder of a separate dnSpy installation. Back up existing dependencies first.
2. Launch dnSpy and press **Ctrl+Alt+M**. Keep **Read only** selected and click **Start**.
3. Copy the local URL into an HTTP/SSE-compatible MCP client. For remote clients, follow the [ngrok instructions](docs/setup.md#remote-access-with-ngrok).
4. Open **examples/bin/Release/netstandard2.0/Cart.dll**. Ask your assistant to open `LiveDemo.Cart.Total` and identify its callers. You should see `Sample`.

> **Keep the full URL private.** Anyone with it can use the enabled tools. Hiding the panel keeps the session active. Click **Stop** to shut down access. Rotate a leaked URL immediately.

## Choose a permission policy

| Mode | Behavior |
|---|---|
| **Read only** | Default. Allows inspection and navigation. Blocks changes to assemblies. |
| **Ask before edits** | Reads run automatically. Write-class calls require local approval. |
| **Ask every time** | Review each tool call on the host machine. |
| **Auto approve all** | After local opt-in, connected clients can edit and capture without further prompts. Use only in an isolated trusted session. |

Screen capture requires confirmation outside Auto approve all. [Full permissions and controls](docs/usage.md#permissions)

## Compatibility and limits

- The build uses pinned dnSpy 6.1.8 contracts. Development testing used dnSpy 6.6.0 x64 on Windows. Test your host version before relying on editor integrations.
- Transport is HTTP + Server-Sent Events, protocol 2024-11-05. No stdio, OAuth or Streamable HTTP endpoint is included.
- The catalog check verifies 55 unique schemas and 220 approval decisions. It does not exercise all 55 operations. Native compilation, backup restoration, external tunneling and client-specific compatibility need broader testing.
- Use only with software you are authorized to analyze. Keep a backup. Native Undo does not cover every direct assembly operation.

## Project

[Contributing](CONTRIBUTING.md) · [Changelog](CHANGELOG.md) · [Issues](https://github.com/AdiKhanOfficial/dnSpy-Live-MCP/issues) · [Private security reporting](SECURITY.md)

Maintained by [AdiKhanOfficial](https://github.com/AdiKhanOfficial). Independent extension for [dnSpy](https://github.com/dnSpy/dnSpy) and [dnSpyEx](https://github.com/dnSpyEx/dnSpy). Built with [dnlib](https://github.com/0xd4d/dnlib), WPF and [Json.NET](https://www.newtonsoft.com/json). The optional [ngrok agent](https://ngrok.com/) is installed separately. Upstream projects retain their own licenses.

Released under the [GNU General Public License v3.0](LICENSE).
