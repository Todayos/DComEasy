using DComEasy.Core.Localization;
using static DComEasy.Core.Common.BackendText;
using System.Security.Principal;
using DComEasy.Core.Environment;

namespace DComEasy.Windows.Inspection;

internal sealed record CurrentUserIdentity(string Name, string Sid)
{
    public LocalizedText? SidText { get; init; }
}

internal interface ICurrentUserReader
{
    CurrentUserIdentity Read();
}

internal sealed class WindowsCurrentUserReader : ICurrentUserReader
{
    public CurrentUserIdentity Read()
    {
        if (!OperatingSystem.IsWindows())
        {
            throw TextException<PlatformNotSupportedException>(B("Platform.CurrentUser"));
        }

        using var identity = WindowsIdentity.GetCurrent();
        return new CurrentUserIdentity(
            identity.Name ?? global::System.Environment.UserName,
            identity.User?.Value ?? Legacy(B("State.Unreadable")))
        {
            SidText = identity.User is null ? B("State.Unreadable") : AsText(identity.User.Value)
        };
    }
}

internal sealed class CurrentUserInspectionSection(ICurrentUserReader reader) : IInspectionSection
{
    internal CurrentUserInspectionSection()
        : this(new WindowsCurrentUserReader())
    {
    }

    public string Name => Legacy(NameText);
    public LocalizedText NameText => B("Category.CurrentUser");

    public Task<IReadOnlyList<InspectionItem>> InspectAsync(
        string? opcUserName,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var identity = reader.Read();
        IReadOnlyList<InspectionItem> items =
        [
            new InspectionItem(
                B("Category.CurrentUser"),
                B("Inspection.RunUser"),
                identity.Name,
                InspectionStatus.Information,
                B("Identity.Sid", identity.SidText ?? AsText(identity.Sid)))
            {
                RequiredValueText = B("Inspection.RunUserRequirement")
            }
        ];
        return Task.FromResult(items);
    }
}
