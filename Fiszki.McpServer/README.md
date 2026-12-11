# Fiszki MCP Server

The Model Context Protocol server of Fiszki: the read-only tools `get_leaderboard` and `get_user_flashcards`
for AI hosts such as Claude and VS Code, protected by access tokens from the Fiszki website.

Everything about it (tools, signing in, connecting a host, Azure configuration, administrators, running it
locally) is in the [MCP Server section of the main README](../README.md#mcp-server). The design and the
rules are in [`openspec/changes/add-mcp-server/`](../openspec/changes/add-mcp-server/).

Quick start, with the website running on http://localhost:5290:

```bash
dotnet run --project Fiszki.McpServer/Fiszki.McpServer.csproj   # http://localhost:5300/mcp
dotnet test Fiszki.McpServer.Tests                              # in memory, with test tokens
```
