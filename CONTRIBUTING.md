# Contributing

Start with a small issue or focused pull request. Use the sample Cart assembly. Keep changes under src, scripts, docs or examples. Never commit private assemblies, tokens, local configuration, generated binaries or a copy of the upstream checkout.

1. Follow [setup](docs/setup.md) and run the Windows build.
2. For tool changes, review the write classification in LiveTools.cs. Check read-only denial, confirmation, cancellation and disconnected clients. Avoid logging arguments or source.
3. Run ` .\scripts\catalog.ps1 -Write` in Windows PowerShell and inspect the diff. Update the expected count if you add tools.
4. Verify a fresh local connection, a selected line, hiding and reopening the panel, and rejection of the previous URL after rotation. Include the tested versions and any gaps in your PR.

Use the [private reporting process](SECURITY.md) for security concerns. Contributions are expected under the repository license.
