using DComEasy.Core.Localization;
using static DComEasy.Core.Common.BackendText;
namespace DComEasy.Windows.Inspection;

internal static class DcomRightsText
{
    private const int KnownMask = 0x1F;

    internal static string Format(int mask) => Legacy(FormatMessage(mask));

    internal static LocalizedText FormatMessage(int mask)
    {
        var names = new List<LocalizedText>();
        if ((mask & 0x01) != 0) names.Add(B("Rights.Execute"));
        if ((mask & 0x02) != 0) names.Add(B("Rights.LocalAccessLaunch"));
        if ((mask & 0x04) != 0) names.Add(B("Rights.RemoteAccessLaunch"));
        if ((mask & 0x08) != 0) names.Add(B("Rights.LocalActivation"));
        if ((mask & 0x10) != 0) names.Add(B("Rights.RemoteActivation"));
        var unknown = mask & ~KnownMask;
        if (unknown != 0) names.Add(B("Rights.Unknown", unknown.ToString("X")));
        return names.Count == 0 ? B("Authentication.None") : JoinText(", ", names);
    }
}
