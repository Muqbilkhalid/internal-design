using Platform.Modules.Files.Application;
using Platform.Modules.Files.Domain;
using Platform.Modules.Projects.Application;
using Platform.Modules.Projects.Domain;
using Platform.Modules.Workflow.Domain;

namespace Platform.UnitTests;

public class B2ProjectUnitTests
{
    private static readonly DateOnly Today = new(2026, 12, 22);
    private static readonly DateTimeOffset Now = new(2026, 12, 22, 9, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Draft_needs_only_a_title()
    {
        Assert.Empty(ProjectValidator.Validate(new ProjectRequest("Villa"), Today, false));
        Assert.Contains("title", ProjectValidator.Validate(new ProjectRequest(" "), Today, false).Keys);
    }

    [Fact]
    public void Active_project_needs_the_mandatory_fields()
    {
        var errors = ProjectValidator.Validate(new ProjectRequest("Villa"), Today, true);
        foreach (var f in new[] { "propertyTypeId", "cityId", "totalAreaM2", "requirements" })
        {
            Assert.Contains(f, errors.Keys);
        }
    }

    [Fact]
    public void Budget_dates_and_ranges_are_checked()
    {
        var errors = ProjectValidator.Validate(new ProjectRequest("V", BudgetFromSar: 10, BudgetToSar: 5, ExpectedCompletionDate: Today, Floors: 0, TotalAreaM2: 0), Today, false);
        Assert.Contains("budgetToSar", errors.Keys);
        Assert.Contains("expectedCompletionDate", errors.Keys);
        Assert.Contains("floors", errors.Keys);
        Assert.Contains("totalAreaM2", errors.Keys);
    }

    [Fact]
    public void Reference_needs_a_file_or_an_https_link()
    {
        Assert.NotEmpty(ProjectValidator.ValidateReference(new AddReferenceRequest()));
        Assert.NotEmpty(ProjectValidator.ValidateReference(new AddReferenceRequest(Url: "http://x.com")));
        Assert.NotEmpty(ProjectValidator.ValidateReference(new AddReferenceRequest(FileId: Guid.NewGuid(), Url: "https://x.com")));
        Assert.Empty(ProjectValidator.ValidateReference(new AddReferenceRequest(Url: "https://x.com/a")));
    }

    [Fact]
    public void Edit_rules_follow_FR26()
    {
        Assert.Null(ProjectRules.CheckEditable("DRAFT", null));
        Assert.Null(ProjectRules.CheckEditable("ACTIVE", null));
        Assert.Equal("project_edit_locked", ProjectRules.CheckEditable("ACTIVE", Now)!.Code);
        Assert.Equal("project_closed", ProjectRules.CheckEditable("COMPLETED", null)!.Code);
        Assert.Equal("project_closed", ProjectRules.CheckCanAddService("CANCELLED")!.Code);
    }

    [Fact]
    public void Required_design_needs_link_or_own_design()
    {
        Assert.True(ProjectRules.DesignInputMissing("IMPLEMENTATION", "REQUIRED", false, false));
        Assert.False(ProjectRules.DesignInputMissing("IMPLEMENTATION", "REQUIRED", true, false));
        Assert.False(ProjectRules.DesignInputMissing("IMPLEMENTATION", "OPTIONAL", false, false));
        Assert.False(ProjectRules.DesignInputMissing("DESIGN", "NONE", false, false));
    }

    [Fact]
    public void References_have_the_agreed_format()
    {
        var key = ProjectRules.CounterKey(Now);
        Assert.Equal("PRJ-2026-000123", ProjectRules.ProjectReferenceOf(key, 123));
        Assert.Equal("PRJ-2026-000123-S02", ProjectRules.ServiceReferenceOf("PRJ-2026-000123", 2));
    }

    [Theory]
    [InlineData("DESIGN", null, null, "T-01")]
    [InlineData("IMPLEMENTATION", null, null, "T-01")]
    [InlineData("IMPLEMENTATION", "DRAFT", "x", "T-02")]
    [InlineData("IMPLEMENTATION", "IN_PROGRESS", "x", "T-02")]
    [InlineData("IMPLEMENTATION", "COMPLETED", "x", "T-01")]
    public void Submission_picks_T01_or_T02(string type, string? linkedStatus, string? link, string expected)
        => Assert.Equal(expected, ServiceTransitions.ForSubmission(type, link is null ? null : Guid.NewGuid(), linkedStatus));

    [Fact]
    public void State_machine_writes_history_from_null_for_draft()
    {
        var s = new ProjectServiceItem { Id = Guid.NewGuid(), ProjectId = Guid.NewGuid(), Status = ServiceStatuses.Draft };
        var uid = Guid.NewGuid();
        var r = ServiceStateMachine.Apply(s, "T-01", StatusActor.Client(uid), Now);
        Assert.True(r.IsSuccess);
        Assert.Equal("SUBMITTED", s.Status);
        Assert.Null(r.Value.FromStatus);
        Assert.Equal("SUBMITTED", r.Value.ToStatus);
        Assert.Equal("CLIENT", r.Value.ActorRole);
        Assert.Equal(Now, s.SubmittedAt);
        Assert.Equal("transition_not_allowed", ServiceStateMachine.Apply(s, "T-01", StatusActor.Client(uid), Now).Error.Code);
        Assert.Equal("transition_not_allowed", ServiceStateMachine.Apply(s, "T-99", StatusActor.Client(uid), Now).Error.Code);
    }

    [Fact]
    public void Upload_allow_list()
    {
        Assert.Null(UploadRules.Validate("plan.PDF", "application/pdf", 10, 1000));
        Assert.Equal("file_type_not_allowed", UploadRules.Validate("run.exe", "application/octet-stream", 10, 1000)!.Code);
        Assert.Equal("file_type_not_allowed", UploadRules.Validate("a.png", "application/pdf", 10, 1000)!.Code);
        Assert.Equal("file_too_large", UploadRules.Validate("a.png", "image/png", 2000, 1000)!.Code);
        Assert.Equal("validation_failed", UploadRules.Validate("a.png", "image/png", 0, 1000)!.Code);
        Assert.False(UploadRules.SignatureMatches("a.png", "MZ\0\0"u8));
        Assert.True(UploadRules.SignatureMatches("a.pdf", "%PDF-1.7"u8));
        Assert.Equal("x.png", UploadRules.SafeName("..\\..\\evil/x.png"));
    }

    [Fact]
    public async Task Dev_scanner_flags_eicar_even_across_chunks()
    {
        var scanner = new DevStubMalwareScanner();
        using var clean = new MemoryStream("hello"u8.ToArray());
        Assert.Equal(ScanVerdict.Clean, (await scanner.ScanAsync(clean, default)).Verdict);
        var bytes = new byte[100000].Concat(System.Text.Encoding.ASCII.GetBytes(DevStubMalwareScanner.Eicar)).ToArray();
        using var bad = new MemoryStream(bytes);
        Assert.Equal(ScanVerdict.Infected, (await scanner.ScanAsync(bad, default)).Verdict);
    }

    [Fact]
    public void Clamav_answers_are_parsed()
    {
        Assert.Equal(ScanVerdict.Clean, ClamAvMalwareScanner.Parse("stream: OK\0").Verdict);
        var found = ClamAvMalwareScanner.Parse("stream: Win.Test.EICAR_HDB-1 FOUND\0");
        Assert.Equal(ScanVerdict.Infected, found.Verdict);
        Assert.Equal("Win.Test.EICAR_HDB-1", found.Signature);
        Assert.Equal(ScanVerdict.Unavailable, ClamAvMalwareScanner.Parse("INSTREAM size limit exceeded. ERROR").Verdict);
    }
}
