using ArchUnitNET.Fluent.Slices;
using ArchUnitNET.xUnit;
using Fiszki.Database;
using Microsoft.AspNetCore.Components.Authorization;
using Xunit;
using static ArchUnitNET.Fluent.ArchRuleDefinition;
using static Fiszki.ArchitectureTests.FiszkiArchitecture;

namespace Fiszki.ArchitectureTests;

/// <summary>
/// Which code may use which, inside and between the Fiszki assemblies.
/// </summary>
/// <remarks>
/// <para>
/// These rules state the intended architecture, not the current code: a rule that fails names code to fix, and
/// a rule is not narrowed or given exceptions to make it pass.
/// </para>
/// <para>
/// The direction between the projects themselves (website and MCP server → Services → Database) is not tested
/// here: the project references enforce it, and a reference the other way would be a cycle MSBuild refuses.
/// </para>
/// </remarks>
public class LayerTests
{
    /// <summary>The composition root of each host: the one place that wires implementations together.</summary>
    private const string CompositionRoot = "Program";

    [Fact]
    public void Website_does_not_depend_on_the_MCP_server() =>
        Types().That().Are(WebHost)
            .Should().NotDependOnAny(McpServerHost)
            .Because("the website and the MCP server are separate hosts that only share Fiszki.Services and Fiszki.Database")
            .Check(Architecture);

    [Fact]
    public void MCP_server_does_not_depend_on_the_website() =>
        Types().That().Are(McpServerHost)
            .Should().NotDependOnAny(WebHost)
            .Because("the website and the MCP server are separate hosts that only share Fiszki.Services and Fiszki.Database")
            .Check(Architecture);

    [Fact]
    public void Blazor_components_and_MCP_tools_do_not_reference_the_database() =>
        Types().That().ResideInNamespaceMatching(@"^Fiszki\.(Components|McpServer\.Tools)(\..*)?$")
            .Should().NotDependOnAny(DatabaseLayer)
            .Because("the presentation layer reaches data only through the services of Fiszki.Services")
            .Check(Architecture);

    [Fact]
    public void Hosts_do_not_read_or_write_data_themselves() =>
        Types().That().Are(WebHost).Or().Are(McpServerHost)
            .Should().NotDependOnAnyTypesThat().ResideInNamespace("Fiszki.Database.Entities")
            .AndShould().NotCallAny(MethodMembers().That().AreDeclaredIn(typeof(FiszkiDbContext)))
            // Registering FiszkiDbContext (AddDbContext, OpenIddict's UseDbContext) is wiring, not data access, and stays allowed.
            .Because("queries belong in Fiszki.Services, where they are tested and reused, not in the hosts")
            .Check(Architecture);

    [Fact]
    public void Hosts_use_services_through_their_interfaces() =>
        Types().That().Are(WebHost).Or().Are(McpServerHost)
            .And().DoNotHaveFullName(CompositionRoot)
            .Should().NotDependOnAnyTypesThat().ResideInNamespaceMatching(@"^Fiszki\.Services\.Services(\..*)?$")
            .Because("outside the composition root, hosts depend on abstractions (dependency inversion), never on service implementations")
            .Check(Architecture);

    [Fact]
    public void Blazor_components_do_not_depend_on_a_concrete_authentication_state_provider() =>
        Types().That().ResideInNamespaceMatching(@"^Fiszki\.Components(\..*)?$")
            .Should().NotDependOnAny(
                Classes().That().AreAssignableTo(typeof(AuthenticationStateProvider)).And().AreNotAbstract())
            .Because("components read the signed-in user through AuthenticationStateProvider and change it through an interface, never by casting to the implementation")
            .Check(Architecture);

    [Fact]
    public void Services_do_not_depend_on_ASP_NET_Core() =>
        Types().That().Are(ServicesLayer)
            .Should().NotDependOnAnyTypesThat().ResideInNamespaceMatching(@"^Microsoft\.AspNetCore(\..*)?$")
            .Because("business logic must stay independent of the web framework that hosts it")
            .Check(Architecture);

    [Fact]
    public void Service_contracts_do_not_expose_database_types() =>
        Types().That().ResideInNamespaceMatching(@"^Fiszki\.Services\.(Interfaces|Models|Commands|DTOs|Exceptions)(\..*)?$")
            .Should().NotDependOnAny(DatabaseLayer)
            .Because("callers of a service must not see EF Core entities or the DbContext")
            .Check(Architecture);

    /// <summary>
    /// A cycle between namespaces ties them together so neither can change or be understood alone
    /// (the acyclic dependencies principle). In ArchUnitNET every namespace under Fiszki is its own slice,
    /// a parent and its sub-namespaces included.
    /// </summary>
    [Fact]
    public void Namespaces_are_free_of_cycles() =>
        SliceRuleDefinition.Slices().Matching("Fiszki.(*)")
            .Should().BeFreeOfCycles()
            .Check(Architecture);
}
