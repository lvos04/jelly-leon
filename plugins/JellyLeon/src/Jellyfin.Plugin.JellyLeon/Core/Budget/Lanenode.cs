using System.Text.RegularExpressions;

namespace Jellyfin.Plugin.JellyLeon.Core.Budget;

/// <summary>
/// De nodevorm die de lanewrapper (B03-063, ADR-0049) mag terugkrijgen: alleen /dev/dri/renderD plus 1 tot 4 cijfers, zoals
/// de wrapper zelf controleert. Staat hier omdat alleen de budgetbeslisser nodes kent (ADR-0018 punt 2).
/// </summary>
internal static partial class Lanenode
{
    internal static bool IsRendernode(string? pad) => pad is not null && Rendernode().IsMatch(pad);

    [GeneratedRegex(@"\A/dev/dri/renderD[0-9]{1,4}\z", RegexOptions.CultureInvariant)]
    private static partial Regex Rendernode();
}
