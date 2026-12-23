using Platform.SharedKernel;

namespace Platform.UnitTests;

public class SearchTextTests
{
    [Theory]
    [InlineData("إسلامـي", "اسلامي")]   // alef hamza + tatweel
    [InlineData("مدرسة", "مدرسه")]                       // ta marbuta
    [InlineData("محمّد", "محمد")]                              // shadda removed
    [InlineData("٢٠٢٥", "2025")]                                                         // Arabic-Indic digits kept as 0-9
    [InlineData("۲۰۲۵", "2025")]                                                         // Persian digits
    [InlineData("فيلا ٢٠٢٥", "فيلا 2025")]
    [InlineData("٢٠ Abc  X", "20 abc  x")]                                                         // the M2-1 proof case
    [InlineData("", "")]
    public void Normalize_matches_the_sql_function(string input, string expected)
        => Assert.Equal(expected, SearchText.Normalize(input));

    [Fact]
    public void Null_is_empty() => Assert.Equal(string.Empty, SearchText.Normalize(null));
}
