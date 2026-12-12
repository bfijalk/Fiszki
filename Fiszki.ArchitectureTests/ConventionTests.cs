using ArchUnitNET.xUnit;
using FluentValidation;
using Microsoft.EntityFrameworkCore;
using Xunit;
using static ArchUnitNET.Fluent.ArchRuleDefinition;
using static Fiszki.ArchitectureTests.FiszkiArchitecture;

namespace Fiszki.ArchitectureTests;

/// <summary>
/// Where things live and how they are named, as the project rules in .ai/agent-rules.md describe it.
/// </summary>
public class ConventionTests
{
    [Fact]
    public void Services_implement_an_interface_from_Interfaces() =>
        Classes().That().ResideInNamespaceMatching(@"^Fiszki\.Services\.Services(\..*)?$")
            .And().HaveNameEndingWith("Service")
            .Should().ImplementAnyInterfaces(
                Interfaces().That().ResideInNamespaceMatching(@"^Fiszki\.Services\.Interfaces(\..*)?$"))
            .Because("services are registered and injected through their interfaces, which the tests can mock")
            .Check(Architecture);

    [Fact]
    public void Validators_live_in_Validation_and_end_with_Validator() =>
        Classes().That().AreAssignableTo(typeof(AbstractValidator<>))
            .Should().ResideInNamespace("Fiszki.Services.Validation")
            .AndShould().HaveNameEndingWith("Validator")
            .Check(Architecture);

    [Fact]
    public void Entity_configurations_live_in_Configurations() =>
        Classes().That().ImplementInterface(typeof(IEntityTypeConfiguration<>))
            .Should().ResideInNamespace("Fiszki.Database.Configurations")
            .AndShould().HaveNameEndingWith("Configuration")
            .Check(Architecture);

    [Fact]
    public void Exceptions_end_with_Exception() =>
        Classes().That().AreAssignableTo(typeof(Exception))
            .Should().HaveNameEndingWith("Exception")
            .Check(Architecture);

    [Fact]
    public void Service_exceptions_live_in_Exceptions() =>
        Classes().That().AreAssignableTo(typeof(Exception)).And().Are(ServicesLayer)
            .Should().ResideInNamespaceMatching(@"^Fiszki\.Services\.Exceptions(\..*)?$")
            .Check(Architecture);

    [Fact]
    public void Interfaces_start_with_I() =>
        Interfaces()
            .Should().HaveNameStartingWith("I")
            .Check(Architecture);
}
