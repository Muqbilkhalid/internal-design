namespace Platform.Modules.Catalog.Domain;

/// <summary>Table <c>catalog_services</c>. Code is immutable; the type is locked once a project service uses it.</summary>
public sealed class CatalogServiceItem
{
    public Guid Id { get; set; }

    public string Code { get; set; } = string.Empty;

    public string NameAr { get; set; } = string.Empty;

    public string NameEn { get; set; } = string.Empty;

    public string? DescriptionAr { get; set; }

    public string? DescriptionEn { get; set; }

    /// <summary>DESIGN or IMPLEMENTATION.</summary>
    public string ServiceType { get; set; } = "DESIGN";

    /// <summary>NONE (design services), REQUIRED or OPTIONAL (implementation services).</summary>
    public string DesignRequirement { get; set; } = "NONE";

    public bool IsActive { get; set; } = true;

    public int DisplayOrder { get; set; }
}

/// <summary>Shape shared by the four lookup tables (property_types, design_styles, space_types, cities).</summary>
public abstract class LookupItem
{
    public Guid Id { get; set; }

    public string Code { get; set; } = string.Empty;

    public string NameAr { get; set; } = string.Empty;

    public string NameEn { get; set; } = string.Empty;

    public bool IsActive { get; set; } = true;

    public int DisplayOrder { get; set; }
}

public sealed class PropertyType : LookupItem;

public sealed class DesignStyle : LookupItem;

public sealed class SpaceType : LookupItem;

public sealed class City : LookupItem;
