using System.Reflection;

namespace Platform.Modules.Identity;

/// <summary>Entry point of the Identity module: its assembly carries the entity configurations.</summary>
public static class IdentityModule
{
    public static Assembly Assembly => typeof(IdentityModule).Assembly;
}
