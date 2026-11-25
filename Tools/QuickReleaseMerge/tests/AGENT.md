# QuickReleaseMerge Tests

- Keep standalone, offline PowerShell regression checks here.
- Extract functions through the PowerShell AST; never run the GUI main entry during unit checks.
- Mock HTTP responses. Never read real credentials or modify game working copies.
- Run with `powershell.exe -NoProfile -ExecutionPolicy Bypass -File tests/Test-TicketServiceIsolation.ps1`.
