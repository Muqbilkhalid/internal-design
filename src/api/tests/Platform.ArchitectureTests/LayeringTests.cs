using System.Reflection;
using NetArchTest.Rules;
using Platform.SharedKernel;

namespace Platform.ArchitectureTests;

public class LayeringTests
{
    private static readonly string[] ModuleNames =
    [
        "Identity", "Users", "Catalog", "Projects", "Workflow", "Assignments",
        "Files", "Chat", "Notifications", "Audit",
    ];

    private static Assembly[] LoadModules() =>
        ModuleNames.Select(name => Assembly.Load("Platform.Modules." + name)).ToArray();

    [Fact]
    public void Every_module_assembly_is_tagged_with_its_module_name()
    {
        foreach (var name in ModuleNames)
        {
            var assembly = Assembly.Load("Platform.Modules." + name);
            var attribute = assembly.GetCustomAttribute<ModuleAttribute>();

            Assert.NotNull(attribute);
            Assert.Equal(name, attribute.Name);
        }
    }

    [Fact]
    public void SharedKernel_depends_on_no_other_platform_assembly()
    {
        var references = typeof(Error).Assembly.GetReferencedAssemblies()
            .Where(a => a.Name!.StartsWith("Platform.", StringComparison.Ordinal));

        Assert.Empty(references);
    }

    [Fact]
    public void Modules_do_not_reference_the_hosts()
    {
        foreach (var assembly in LoadModules())
        {
            var references = assembly.GetReferencedAssemblies().Select(a => a.Name);

            Assert.DoesNotContain("Platform.Api", references);
            Assert.DoesNotContain("Platform.Worker", references);
        }
    }

    [Fact]
    public void Domain_namespaces_do_not_depend_on_frameworks()
    {
        foreach (var assembly in LoadModules())
        {
            var result = Types.InAssembly(assembly)
                .That().ResideInNamespaceContaining(".Domain")
                .ShouldNot().HaveDependencyOnAny("Microsoft.EntityFrameworkCore", "Microsoft.AspNetCore", "Npgsql")
                .GetResult();

            Assert.True(result.IsSuccessful, assembly.GetName().Name);
        }
    }
}
