namespace Platform.SharedKernel;

/// <summary>Marks an assembly as a business module (applied by MSBuild in src/Directory.Build.props).</summary>
[AttributeUsage(AttributeTargets.Assembly)]
public sealed class ModuleAttribute(string name) : Attribute
{
    public string Name { get; } = name;
}
