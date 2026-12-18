# Security and private reporting

Use only on assemblies and systems you are authorized to inspect. Run dnSpy as an ordinary Windows user in an isolated workspace. Treat unknown binaries, decompiled comments and tool output as untrusted input.

## Threat model

- A full URL is a credential. Anyone who has it can invoke every operation permitted by the current policy. There is no per-client identity or OAuth. Never share the key, session URL or client config in a recording, issue or support ticket.
- The listener uses localhost and checks the peer address. A tunnel forwards external requests through a local agent. Keep the tunnel disconnected unless required. Avoid other untrusted local processes. Health information is unauthenticated.
- The URL key is generated locally and saved using Windows DPAPI for the current user. Software running as that user can potentially read it. URL paths may appear in proxy logs, clipboard history or client telemetry. Disabling agent inspection does not rule out other logging.
- Keys are shared across clients and local and tunnel endpoints. Use **Rotate URL key** immediately after suspected exposure. Stop the server, disconnect any external tunnels and review local files. If the ngrok token leaked, revoke it separately in ngrok.
- Read only still exposes source code and can change the active view. Review files for sensitive data before connecting a cloud assistant. Auto approve all grants broad access including captures, editing and filesystem writes under the host account. Keep it off for untrusted clients.
- The tool panel can be hidden while access remains active. Confirm Stop before leaving a session. Cancellation cannot reverse finished changes.
- The public source does not write an ngrok authtoken file. Earlier local builds may have left a file named mcp_ngrok_token.txt in the dnSpy roaming profile. Check that profile when migrating. Do not send its contents to anyone.

## Reporting

Please use GitHub private vulnerability reporting on the repository Security tab when enabled. If unavailable, contact [AdiKhanOfficial](https://github.com/AdiKhanOfficial) privately via a published contact method or request a private channel without disclosing details. Include the commit, Windows and dnSpy versions, impact and a minimal synthetic reproduction. Never include secrets, customer data or proprietary binaries.
