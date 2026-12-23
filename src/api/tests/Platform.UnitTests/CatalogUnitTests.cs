using System.Text.Json;
using Platform.Modules.Catalog.Application;
using Platform.SharedKernel;

namespace Platform.UnitTests;

public sealed class CatalogUnitTests
{
    private static CatalogServiceRequest Service(string? code = "D-01", string? type = "Design", string? requirement = null, string? nameAr = "تصميم", string? nameEn = "Design")
        => new(code, nameAr, nameEn, null, null, type, requirement, null);

    [Fact]
    public void Valid_design_service_gets_requirement_none_and_upper_case_values()
    {
        var (values, errors) = CatalogValidator.Service(Service("d-07", "design"));
        Assert.Empty(errors);
        Assert.Equal("D-07", values!.Code);
        Assert.Equal("DESIGN", values.Type);
        Assert.Equal("NONE", values.DesignRequirement);
        Assert.Equal(0, values.DisplayOrder);
    }

    [Fact]
    public void Implementation_defaults_to_required_and_accepts_optional()
    {
        Assert.Equal("REQUIRED", CatalogValidator.Service(Service("I-01", "Implementation")).Values!.DesignRequirement);
        Assert.Equal("OPTIONAL", CatalogValidator.Service(Service("I-02", "Implementation", "Optional")).Values!.DesignRequirement);
        Assert.Contains("designRequirement", CatalogValidator.Service(Service("I-03", "Implementation", "None")).Errors.Keys);
        Assert.Contains("designRequirement", CatalogValidator.Service(Service("D-03", "Design", "Required")).Errors.Keys);
    }

    [Theory]
    [InlineData("X-01", "Design")]
    [InlineData("D-1", "Design")]
    [InlineData("I-01", "Design")]   // prefix must match the type
    [InlineData("D-01", "Other")]
    public void Bad_code_or_type_is_a_field_error(string code, string type)
    {
        var (values, errors) = CatalogValidator.Service(Service(code, type));
        Assert.Null(values);
        Assert.True(errors.ContainsKey("code") || errors.ContainsKey("type"));
    }

    [Fact]
    public void Names_are_required_and_limited()
    {
        Assert.Contains("nameAr", CatalogValidator.Service(Service(nameAr: " ")).Errors.Keys);
        Assert.Contains("nameEn", CatalogValidator.Service(Service(nameEn: new string('x', 151))).Errors.Keys);
        Assert.Contains("body", CatalogValidator.Service(null).Errors.Keys);
    }

    [Fact]
    public void Lookup_code_is_required_on_create_only_and_must_be_upper_snake()
    {
        Assert.Contains("code", CatalogValidator.Lookup(new LookupRequest(null, "ا", "a", null), codeRequired: true).Errors.Keys);
        Assert.Contains("code", CatalogValidator.Lookup(new LookupRequest("bad code", "ا", "a", null), codeRequired: false).Errors.Keys);
        Assert.Null(CatalogValidator.Lookup(new LookupRequest(null, "ا", "a", null), codeRequired: false).Values!.Code);
        Assert.Equal("VILLA_2", CatalogValidator.Lookup(new LookupRequest("villa_2", "فيلا", "Villa", 3), codeRequired: true).Values!.Code);
    }

    [Fact]
    public void Audit_json_masks_personal_values_and_keeps_the_rest()
    {
        var json = AuditJson.Serialize(new { Email = "a@b.sa", FullName = "Ali", MobileE164 = "+966500000000", NameEn = "Villa", Nested = new { PasswordHash = "x", Code = "V" } });
        var root = JsonDocument.Parse(json!).RootElement;
        Assert.Equal("***", root.GetProperty("email").GetString());
        Assert.Equal("***", root.GetProperty("fullName").GetString());
        Assert.Equal("***", root.GetProperty("mobileE164").GetString());
        Assert.Equal("Villa", root.GetProperty("nameEn").GetString());
        Assert.Equal("***", root.GetProperty("nested").GetProperty("passwordHash").GetString());
        Assert.Equal("V", root.GetProperty("nested").GetProperty("code").GetString());
        Assert.Null(AuditJson.Serialize(null));
    }
}
