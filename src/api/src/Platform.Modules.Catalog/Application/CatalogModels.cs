using System.Text.RegularExpressions;
using Platform.SharedKernel;

namespace Platform.Modules.Catalog.Application;

/// <summary>Catalog item as the admin sees it. <see cref="InUse"/> = a project service already uses it (type is locked).</summary>
public sealed record CatalogServiceDto(
    Guid Id, string Code, string NameAr, string NameEn, string? DescriptionAr, string? DescriptionEn,
    string Type, string DesignRequirement, bool IsActive, int DisplayOrder, bool InUse);

/// <summary>Catalog item as clients and freelancers see it (active items only).</summary>
public sealed record PublicCatalogServiceDto(
    Guid Id, string Code, string NameAr, string NameEn, string? DescriptionAr, string? DescriptionEn,
    string Type, string DesignRequirement, int DisplayOrder);

/// <summary>Create / update body. <c>Code</c> and <c>Type</c> may be sent on update but must equal the stored values once locked.</summary>
public sealed record CatalogServiceRequest(
    string? Code, string? NameAr, string? NameEn, string? DescriptionAr, string? DescriptionEn,
    string? Type, string? DesignRequirement, int? DisplayOrder);

public sealed record LookupDto(Guid Id, string Code, string NameAr, string NameEn, bool IsActive, int DisplayOrder);

public sealed record PublicLookupDto(Guid Id, string Code, string NameAr, string NameEn, int DisplayOrder);

public sealed record LookupRequest(string? Code, string? NameAr, string? NameEn, int? DisplayOrder);

/// <summary>Stable error codes of this module (409 for the conflicts, 400 <c>validation_failed</c> with field errors).</summary>
public static class CatalogErrors
{
    public static readonly Error NotFound = new("not_found", "The item does not exist.");
    public static readonly Error CodeExists = new("code_already_exists", "An item with this code already exists.");
    public static readonly Error NameExists = new("name_already_exists", "An item with this name already exists.");
    public static readonly Error ServiceLocked = new("catalog_service_locked", "The code and type of a catalog service cannot change.");
    public static readonly Error LookupCodeLocked = new("lookup_code_locked", "The code of a lookup value cannot change.");

    public static Error Invalid(Dictionary<string, string[]> errors) => new("validation_failed", "One or more fields are invalid.", errors);
}

/// <summary>Pure validation of the admin request bodies (unit-tested; no database).</summary>
public static partial class CatalogValidator
{
    public const string Design = "DESIGN";
    public const string Implementation = "IMPLEMENTATION";

    [GeneratedRegex("^[DI]-[0-9]{2,3}$")]
    private static partial Regex ServiceCode();

    [GeneratedRegex("^[A-Z0-9_]{1,40}$")]
    private static partial Regex LookupCode();

    /// <summary>Normalized values of a valid catalog request, or the field errors.</summary>
    public static (CatalogValues? Values, Dictionary<string, string[]> Errors) Service(CatalogServiceRequest? request)
    {
        var errors = new Dictionary<string, string[]>();
        if (request is null)
        {
            errors["body"] = ["required"];
            return (null, errors);
        }

        var type = request.Type?.Trim().ToUpperInvariant();
        if (type is not (Design or Implementation))
        {
            errors["type"] = ["invalid"];
        }

        var code = request.Code?.Trim().ToUpperInvariant();
        if (string.IsNullOrEmpty(code) || !ServiceCode().IsMatch(code))
        {
            errors["code"] = ["invalid_format"];   // D-01 / I-01
        }
        else if (type is Design or Implementation && code[0] != (type == Design ? 'D' : 'I'))
        {
            errors["code"] = ["prefix_must_match_type"];
        }

        Text(errors, "nameAr", request.NameAr, 150, required: true);
        Text(errors, "nameEn", request.NameEn, 150, required: true);
        Text(errors, "descriptionAr", request.DescriptionAr, 2000, required: false);
        Text(errors, "descriptionEn", request.DescriptionEn, 2000, required: false);
        if (request.DisplayOrder is < 0)
        {
            errors["displayOrder"] = ["min_0"];
        }

        var requirement = request.DesignRequirement?.Trim().ToUpperInvariant();
        if (type == Design)
        {
            if (requirement is not (null or "" or "NONE"))
            {
                errors["designRequirement"] = ["design_services_need_none"];
            }

            requirement = "NONE";
        }
        else if (type == Implementation)
        {
            requirement = string.IsNullOrEmpty(requirement) ? "REQUIRED" : requirement;
            if (requirement is not ("REQUIRED" or "OPTIONAL"))
            {
                errors["designRequirement"] = ["required_or_optional"];
            }
        }

        if (errors.Count > 0)
        {
            return (null, errors);
        }

        return (new CatalogValues(code!, request.NameAr!.Trim(), request.NameEn!.Trim(), Blank(request.DescriptionAr), Blank(request.DescriptionEn),
            type!, requirement!, request.DisplayOrder ?? 0), errors);
    }

    /// <summary>Normalized values of a valid lookup request, or the field errors. <paramref name="codeRequired"/> is true on create.</summary>
    public static (LookupValues? Values, Dictionary<string, string[]> Errors) Lookup(LookupRequest? request, bool codeRequired)
    {
        var errors = new Dictionary<string, string[]>();
        if (request is null)
        {
            errors["body"] = ["required"];
            return (null, errors);
        }

        var code = request.Code?.Trim().ToUpperInvariant();
        if ((codeRequired || !string.IsNullOrEmpty(code)) && (string.IsNullOrEmpty(code) || !LookupCode().IsMatch(code)))
        {
            errors["code"] = ["invalid_format"];   // A-Z, 0-9, _
        }

        Text(errors, "nameAr", request.NameAr, 100, required: true);
        Text(errors, "nameEn", request.NameEn, 100, required: true);
        if (request.DisplayOrder is < 0)
        {
            errors["displayOrder"] = ["min_0"];
        }

        return errors.Count > 0
            ? (null, errors)
            : (new LookupValues(string.IsNullOrEmpty(code) ? null : code, request.NameAr!.Trim(), request.NameEn!.Trim(), request.DisplayOrder ?? 0), errors);
    }

    private static string? Blank(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static void Text(Dictionary<string, string[]> errors, string field, string? value, int max, bool required)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            if (required)
            {
                errors[field] = ["required"];
            }
        }
        else if (value.Trim().Length > max)
        {
            errors[field] = [$"max_{max}"];
        }
    }
}

public sealed record CatalogValues(
    string Code, string NameAr, string NameEn, string? DescriptionAr, string? DescriptionEn, string Type, string DesignRequirement, int DisplayOrder);

public sealed record LookupValues(string? Code, string NameAr, string NameEn, int DisplayOrder);
