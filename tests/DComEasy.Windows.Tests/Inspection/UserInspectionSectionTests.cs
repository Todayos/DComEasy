using DComEasy.Core.Common;
using DComEasy.Core.Environment;
using DComEasy.Core.Users;
using DComEasy.Windows.Inspection;

namespace DComEasy.Windows.Tests.Inspection;

public sealed class UserInspectionSectionTests
{
    [Fact]
    public async Task Missing_document_user_is_reported_as_not_configured()
    {
        var section = new UserInspectionSection(new MissingUserLookup());

        var item = Assert.Single(await section.InspectAsync("opcuser", default));

        Assert.Equal(InspectionStatus.Failed, item.Status);
        Assert.Equal("不存在", item.Value);
        Assert.Equal("本地用户存在且已启用", item.RequiredValue);
    }

    private sealed class MissingUserLookup : ILocalUserLookup
    {
        public Task<OperationResult<LocalUserCheck>> LookupAsync(
            string userName,
            CancellationToken cancellationToken) =>
            Task.FromResult(OperationResult<LocalUserCheck>.Success(
                new LocalUserCheck(userName, null, LocalUserState.Missing, PasswordValid: false)));
    }
}
