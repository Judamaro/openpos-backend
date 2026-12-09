// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.ArchitectureTests;

/// <summary>Every error code of Annex C has a Spanish and an English title in the resources of the Web building block (OSS-03).</summary>
public sealed class ErrorTitlesTests
{
    private static readonly System.Resources.ResourceManager Resources = new("OpenPos.Web.Resources.ErrorTitles", typeof(OpenPos.Web.Problems.ErrorTitleProvider).Assembly);

    public static TheoryData<string> Codes()
    {
        var data = new TheoryData<string>();
        foreach (var field in typeof(ErrorCodes).GetFields(BindingFlags.Public | BindingFlags.Static).Where(field => field is { IsLiteral: true } && field.FieldType == typeof(string)))
        {
            data.Add((string)field.GetRawConstantValue()!);
        }

        return data;
    }

    [Theory]
    [MemberData(nameof(Codes))]
    public void EveryErrorCode_HasASpanishAndAnEnglishTitle(string code)
    {
        // The neutral resources are Spanish; the English ones are a satellite. GetResourceSet without parents does not fall back to the other language.
        var spanish = Resources.GetResourceSet(System.Globalization.CultureInfo.InvariantCulture, createIfNotExists: true, tryParents: false)?.GetString(code);
        var english = Resources.GetResourceSet(System.Globalization.CultureInfo.GetCultureInfo("en"), createIfNotExists: true, tryParents: false)?.GetString(code);

        Assert.False(string.IsNullOrWhiteSpace(spanish), $"{code} has no Spanish title");
        Assert.False(string.IsNullOrWhiteSpace(english), $"{code} has no English title");
    }
}
