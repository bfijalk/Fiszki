using Assembly = System.Reflection.Assembly;
using ArchUnitNET.Domain;
using ArchUnitNET.Fluent;
using ArchUnitNET.Loader;
using static ArchUnitNET.Fluent.ArchRuleDefinition;

namespace Fiszki.ArchitectureTests;

/// <summary>
/// The Fiszki assemblies loaded once for every architecture rule, and the layers the rules talk about.
/// </summary>
/// <remarks>
/// Each assembly is found through one of its types, never through <c>Program</c>: the website and the
/// MCP server both declare a global <c>Program</c> class, so <c>typeof(Program)</c> would be ambiguous here.
/// </remarks>
internal static class FiszkiArchitecture
{
    public static readonly Assembly DatabaseAssembly = typeof(Fiszki.Database.FiszkiDbContext).Assembly;
    public static readonly Assembly ServicesAssembly = typeof(Fiszki.Services.Interfaces.IFlashcardService).Assembly;
    public static readonly Assembly WebAssembly = typeof(Fiszki.OAuth.OAuthOptions).Assembly;
    public static readonly Assembly McpServerAssembly = typeof(Fiszki.McpServer.Tools.FiszkiTools).Assembly;

    public static readonly Architecture Architecture = new ArchLoader()
        .LoadAssemblies(DatabaseAssembly, ServicesAssembly, WebAssembly, McpServerAssembly)
        .Build();

    public static readonly IObjectProvider<IType> DatabaseLayer =
        Types().That().ResideInAssembly(DatabaseAssembly).As("Database layer (Fiszki.Database)");

    public static readonly IObjectProvider<IType> ServicesLayer =
        Types().That().ResideInAssembly(ServicesAssembly).As("Services layer (Fiszki.Services)");

    public static readonly IObjectProvider<IType> WebHost =
        Types().That().ResideInAssembly(WebAssembly).As("Website (Fiszki)");

    public static readonly IObjectProvider<IType> McpServerHost =
        Types().That().ResideInAssembly(McpServerAssembly).As("MCP server (Fiszki.McpServer)");
}
