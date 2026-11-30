using System.Globalization;
using Dalamud.Interface;
using Dalamud.Interface.ManagedFontAtlas;

namespace XIV.fm.Plugin.UI;

/// <summary>
/// The font listening cards draw with: Dalamud's default font, plus glyphs from Windows' own fonts for
/// the scripts track titles often use but the default font lacks (accented Latin, Greek, Cyrillic,
/// Chinese, Korean). Until it is built, cards fall back to the default font.
/// </summary>
internal static class CardFont
{
    // Inclusive codepoint pairs, zero-terminated, as ImGui expects.
    private static readonly ushort[] WesternRanges =
    [
        0x0100, 0x024F, // Latin Extended-A and -B (ā, ő, ș …)
        0x0250, 0x02FF, // IPA and spacing modifiers
        0x0300, 0x036F, // combining diacritics
        0x0370, 0x03FF, // Greek
        0x0400, 0x04FF, // Cyrillic
        0x1E00, 0x1EFF, // Latin Extended Additional (Vietnamese)
        0x2000, 0x206F, // general punctuation
        0,
    ];

    private static readonly ushort[] ChineseRanges =
    [
        0x2E80, 0x2FDF, // CJK radicals
        0x3000, 0x303F, // CJK punctuation
        0x3100, 0x312F, // Bopomofo
        0x4E00, 0x9FFF, // CJK unified ideographs (simplified and traditional)
        0xF900, 0xFAFF, // CJK compatibility ideographs
        0xFF00, 0xFFEF, // full-width forms
        0,
    ];

    private static readonly ushort[] KoreanRanges =
    [
        0x1100, 0x11FF, // Hangul Jamo
        0x3130, 0x318F, // Hangul compatibility Jamo
        0xAC00, 0xD7A3, // Hangul syllables
        0,
    ];

    private static IFontHandle? handle;

    public static void Initialize(IUiBuilder uiBuilder)
    {
        handle?.Dispose();
        handle = uiBuilder.FontAtlas.NewDelegateFontHandle(build => build.OnPreBuild(toolkit =>
        {
            var font = toolkit.AddDalamudDefaultFont(-1, null);
            toolkit.AttachWindowsDefaultFont(
                CultureInfo.GetCultureInfo("en-US"),
                new SafeFontConfig { MergeFont = font, GlyphRanges = WesternRanges });
            toolkit.AttachWindowsDefaultFont(
                CultureInfo.GetCultureInfo("zh-CN"),
                new SafeFontConfig { MergeFont = font, GlyphRanges = ChineseRanges });
            toolkit.AttachWindowsDefaultFont(
                CultureInfo.GetCultureInfo("ko-KR"),
                new SafeFontConfig { MergeFont = font, GlyphRanges = KoreanRanges });
            toolkit.AttachExtraGlyphsForDalamudLanguage(new SafeFontConfig { MergeFont = font });
        }));
    }

    /// <summary>Switches ImGui to the card font for the returned scope, when it is ready.</summary>
    public static IDisposable? Push() => handle is { Available: true } ready ? ready.Push() : null;

    public static void Dispose()
    {
        handle?.Dispose();
        handle = null;
    }
}
