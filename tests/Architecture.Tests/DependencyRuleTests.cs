using Xunit;

namespace HelloWorld.Architecture.Tests;

/// <summary>Enforces the dependency rules in ADR-0012.</summary>
public sealed class DependencyRuleTests
{
    private static readonly IReadOnlyList<SourceProject> _projects = SourceProject.LoadAll();

    [Fact]
    public void Domain_has_no_dependencies()
    {
        var domain = Find("CommandService.Domain");

        Assert.Empty(domain.ProjectReferences);
        Assert.Empty(domain.PackageReferences);
    }

    [Fact]
    public void Contracts_have_no_dependencies()
    {
        var contracts = Find("Contracts");

        Assert.Empty(contracts.ProjectReferences);
        Assert.Empty(contracts.PackageReferences);
    }

    [Fact]
    public void Application_references_only_domain()
    {
        Assert.Equal(["CommandService.Domain"], Find("CommandService.Application").ProjectReferences);
    }

    [Fact]
    public void Application_uses_only_approved_packages()
    {
        // Database, messaging and web packages belong in the outer layers.
        string[] approved = ["FluentValidation.DependencyInjectionExtensions", "MediatR", "Microsoft.Extensions.Logging.Abstractions"];

        Assert.Empty(Find("CommandService.Application").PackageReferences.Except(approved));
    }

    [Fact]
    public void Infrastructure_does_not_reference_api()
    {
        Assert.DoesNotContain("CommandService.Api", Find("CommandService.Infrastructure").ProjectReferences);
    }

    [Fact]
    public void Query_api_only_reads_the_database()
    {
        // No messaging: a query must never publish or consume events.
        Assert.Equal(["ReadSide.Persistence", "ServiceDefaults"], Find("ReadSide.QueryApi").ProjectReferences);
    }

    [Fact]
    public void Projects_reference_only_their_own_service_or_shared_code()
    {
        var violations =
            from project in _projects
            from reference in project.ProjectReferences
            let target = Find(reference)
            where target.Area != project.Area && target.Area != SourceProject.SharedArea
            select $"{project.Name} -> {target.Name}";

        Assert.Empty(violations);
    }

    private static SourceProject Find(string name) => Assert.Single(_projects, project => project.Name == name);
}
