using System.Reflection;

namespace Platform.ArchitectureTests;

/// <summary>
/// R-3 (Tech Lead review of B2): the status of a project service is changed only by the workflow engine
/// (<c>ServiceStateMachine.Apply</c>, reached through <c>ServiceStatusChanger</c>) so that every change has its history row. The only other
/// place that may assign it is the creation of a new service in DRAFT (entering DRAFT is not a transition, SRS 4.2).
/// The test reads the compiled code of every module and of the API: any method that calls the setter of <c>ProjectServiceItem.Status</c> must be on the list below.
/// </summary>
public class StatusEngineTests
{
    private static readonly string[] Hosts = ["Platform.Api", "Platform.Worker"];

    private static readonly string[] Modules =
    [
        "Identity", "Users", "Catalog", "Projects", "Workflow", "Assignments", "Files", "Chat", "Notifications", "Audit",
    ];

    /// <summary>Methods allowed to assign the status: the engine, and the creation of a DRAFT service.</summary>
    private static readonly string[] Allowed =
    [
        "Platform.Modules.Workflow.Domain.ServiceStateMachine.Apply",
    ];

    private static bool IsDraftCreation(string method) => method.StartsWith("Platform.Modules.Projects.Application.ProjectsService.", StringComparison.Ordinal) && method.Contains("AddService", StringComparison.Ordinal);

    [Fact]
    public void R3_service_status_is_assigned_only_by_the_state_machine()
    {
        var workflow = Assembly.Load("Platform.Modules.Workflow");
        var setter = workflow.GetType("Platform.Modules.Workflow.Domain.ProjectServiceItem")!.GetProperty("Status")!.SetMethod!;
        var callers = new SortedSet<string>(StringComparer.Ordinal);
        var assemblies = Modules.Select(m => "Platform.Modules." + m).Concat(Hosts).Select(n =>
        {
            try { return Assembly.Load(n); }
            catch (FileNotFoundException) { return null; }
        }).Where(a => a is not null);

        foreach (var assembly in assemblies)
        {
            foreach (var type in SafeTypes(assembly!))
            {
                foreach (var method in type.GetMembers(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly).OfType<MethodBase>())
                {
                    if (CallsSetter(method, setter))
                    {
                        callers.Add(NameOf(method));
                    }
                }
            }
        }

        var unexpected = callers.Where(c => !Allowed.Contains(c) && !IsDraftCreation(c)).ToList();
        Assert.True(unexpected.Count == 0, "These methods assign ProjectServiceItem.Status outside the workflow engine: " + string.Join(", ", unexpected));
        Assert.Contains("Platform.Modules.Workflow.Domain.ServiceStateMachine.Apply", callers);   // the scan really sees calls
    }

    [Fact]
    public void Every_transition_of_the_table_has_a_unique_code_and_B3_codes_exist()
    {
        var table = Assembly.Load("Platform.Modules.Workflow").GetType("Platform.Modules.Workflow.Domain.ServiceTransitions")!;
        var all = (System.Collections.IEnumerable)table.GetField("All")!.GetValue(null)!;
        var codes = all.Cast<object>().Select(t => (string)t.GetType().GetProperty("Code")!.GetValue(t)!).ToList();

        Assert.Equal(codes.Count, codes.Distinct().Count());
        for (var i = 1; i <= 22; i++)
        {
            Assert.Contains($"T-{i:00}", codes);
        }
    }

    private static string NameOf(MethodBase method)
    {
        // a compiler-generated closure or async state machine belongs to the method that declared it
        var type = method.DeclaringType!;
        while (type.DeclaringType is not null)
        {
            type = type.DeclaringType;
        }

        var name = method.Name;
        if (method.DeclaringType!.DeclaringType is not null)
        {
            var generated = method.DeclaringType.Name;   // e.g. <AddServiceAsync>d__3
            var start = generated.IndexOf('<', StringComparison.Ordinal);
            var end = generated.IndexOf('>', StringComparison.Ordinal);
            if (start == 0 && end > 1)
            {
                name = generated[1..end];
            }
        }

        return type.FullName + "." + name;
    }

    private static IEnumerable<Type> SafeTypes(Assembly assembly)
    {
        try { return assembly.GetTypes(); }
        catch (ReflectionTypeLoadException ex) { return ex.Types.Where(t => t is not null)!; }
    }

    /// <summary>True when the method's IL contains a call or callvirt that resolves to <paramref name="target"/>.</summary>
    private static bool CallsSetter(MethodBase method, MethodInfo target)
    {
        byte[]? il;
        try { il = method.GetMethodBody()?.GetILAsByteArray(); }
        catch (Exception) { return false; }
        if (il is null) { return false; }

        for (var i = 0; i + 4 < il.Length; i++)
        {
            if (il[i] is not (0x28 or 0x6F)) { continue; }   // call, callvirt
            var token = BitConverter.ToInt32(il, i + 1);
            var table = (token >> 24) & 0xFF;
            if (table is not (0x06 or 0x0A or 0x2B)) { continue; }   // MethodDef, MemberRef, MethodSpec

            try
            {
                var resolved = method.Module.ResolveMethod(token, method.DeclaringType!.IsGenericType ? method.DeclaringType.GetGenericArguments() : null, method is MethodInfo { IsGenericMethod: true } mi ? mi.GetGenericArguments() : null);
                if (resolved is not null && resolved.MetadataToken == target.MetadataToken && resolved.Module == target.Module)
                {
                    return true;
                }
            }
            catch (Exception)
            {
                // not a method token: the byte pattern was only a coincidence
            }
        }

        return false;
    }
}
