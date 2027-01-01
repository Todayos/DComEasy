using DComEasy.Core.Common;
using DComEasy.Core.Users;
using DComEasy.Windows.Users;
using System.Runtime.InteropServices;

namespace DComEasy.Windows.Tests.Users;

public sealed class WindowsLocalUserServiceTests
{
    [AccountCreationFact]
    public async Task Created_local_user_can_be_deleted_and_recreated_without_password_expiry()
    {
        var name = "DCE_Test_" + Guid.NewGuid().ToString("N")[..8];
        var native = new LocalUserNative();
        Assert.Null(native.Get(name).Value);

        try
        {
            var credential = new LocalCredential(name, "Dce!" + Guid.NewGuid().ToString("N") + "a9");
            var result = await new WindowsLocalUserService().CreateAsync(credential, default);
            Assert.True(result.IsSuccess, result.Error?.ToString());

            var created = native.Get(name);
            Assert.True(created.IsSuccess, created.Error?.ToString());
            Assert.NotNull(created.Value);
            Assert.Equal(result.Value!.Sid!.Value.Value, created.Value.Sid);
            Assert.NotEqual(0u, created.Value.Flags & 0x00010000u); // UF_DONT_EXPIRE_PASSWD
            Assert.Equal(LocalUserState.Enabled, result.Value.State);

            var service = new WindowsLocalUserService();
            var target = await service.InspectDeletionAsync(name, default);
            Assert.True(target.IsSuccess, target.Error?.ToString());
            var deleted = await service.DeleteAsync(target.Value!, default);
            Assert.True(deleted.IsSuccess, deleted.Error?.ToString());
            Assert.Null(native.Get(name).Value);

            var recreated = await service.CreateAsync(credential, default);
            Assert.True(recreated.IsSuccess, recreated.Error?.ToString());
            Assert.NotEqual(result.Value.Sid, recreated.Value!.Sid);
            Assert.NotEqual(0u, native.Get(name).Value!.Flags & 0x00010000u);
        }
        finally
        {
            if (native.Get(name).Value is not null)
                Assert.Equal(0, NetUserDel(null, name));
        }
    }

    [DllImport("netapi32.dll", CharSet = CharSet.Unicode)]
    private static extern int NetUserDel(string? serverName, string userName);

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Preview_validates_password_without_writing_user_audit(bool passwordValid)
    {
        var native = new FakeLocalUserNative { Existing = EnabledUser(), PasswordValid = passwordValid };
        var logger = new RejectWritesLogger();
        var service = new WindowsLocalUserService(native, logger);
        var result = await service.CheckReadOnlyAsync(new LocalCredential("opcuser", "password"), default);
        Assert.Equal(passwordValid, result.IsSuccess);
        Assert.Equal(1, native.ValidateCalls);
        Assert.Equal(0, native.AddCalls);
    }

    private sealed class RejectWritesLogger : DComEasy.Core.Environment.IAuditLogger
    {
        public Task WriteAsync(string eventName, IReadOnlyDictionary<string, object?> fields, CancellationToken token) =>
            throw new InvalidOperationException("Preview must not write audit logs.");
    }

    [Fact]
    public async Task Lookup_reads_existing_user_without_password_validation_or_add()
    {
        var native = new FakeLocalUserNative
        {
            Existing = EnabledUser()
        };
        var service = new WindowsLocalUserService(native);

        var result = await service.LookupAsync("opcuser", default);

        Assert.True(result.IsSuccess);
        Assert.Equal("S-1-5-21-1-2-3-1001", result.Value!.Sid!.Value.Value);
        Assert.Equal(0, native.ValidateCalls);
        Assert.Equal(0, native.AddCalls);
    }

    [Fact]
    public async Task Existing_user_with_correct_password_is_reused_without_add()
    {
        var native = new FakeLocalUserNative
        {
            Existing = EnabledUser(),
            PasswordValid = true
        };
        var service = new WindowsLocalUserService(native);

        var result = await service.CheckAsync(
            new LocalCredential("opcuser", "correct"),
            default);

        Assert.True(result.IsSuccess);
        Assert.Equal(LocalUserState.Enabled, result.Value!.State);
        Assert.True(result.Value.PasswordValid);
        Assert.Equal(0, native.AddCalls);
    }

    [Fact]
    public async Task Delete_rejects_account_without_DComEasy_marker()
    {
        var native = new FakeLocalUserNative { Existing = EnabledUser() };
        var service = new WindowsLocalUserService(native);

        var result = await service.InspectDeletionAsync("opcuser", default);

        Assert.False(result.IsSuccess);
        Assert.Equal("user.delete-unmanaged", result.Error!.Stage);
        Assert.Equal(0, native.DeleteCalls);
    }

    [Fact]
    public async Task Delete_rechecks_sid_before_removing_a_managed_account()
    {
        var native = new FakeLocalUserNative
        {
            Existing = EnabledUser() with { Comment = "DComEasy 创建的 OPC DCOM 本地用户" }
        };
        var service = new WindowsLocalUserService(native);
        var target = await service.InspectDeletionAsync("opcuser", default);
        Assert.True(target.IsSuccess);
        native.Existing = native.Existing! with { Sid = "S-1-5-21-1-2-3-2002" };

        var result = await service.DeleteAsync(target.Value!, default);

        Assert.False(result.IsSuccess);
        Assert.Equal("user.delete-changed", result.Error!.Stage);
        Assert.Equal(0, native.DeleteCalls);
    }

    [Fact]
    public async Task Delete_removes_only_the_confirmed_managed_account()
    {
        var native = new FakeLocalUserNative
        {
            Existing = EnabledUser() with { Comment = "DComEasy 创建的 OPC DCOM 本地用户" }
        };
        var service = new WindowsLocalUserService(native);
        var target = await service.InspectDeletionAsync("opcuser", default);
        Assert.True(target.IsSuccess);

        var result = await service.DeleteAsync(target.Value!, default);

        Assert.True(result.IsSuccess);
        Assert.Equal(1, native.DeleteCalls);
        Assert.Null(native.Existing);
    }

    [Fact]
    public async Task Existing_user_with_wrong_password_returns_1326_without_add()
    {
        var native = new FakeLocalUserNative
        {
            Existing = EnabledUser(),
            PasswordValid = false
        };
        var service = new WindowsLocalUserService(native);

        var result = await service.CheckAsync(
            new LocalCredential("opcuser", "wrong"),
            default);

        Assert.False(result.IsSuccess);
        Assert.Equal("user.password", result.Error!.Stage);
        Assert.Equal("1326", result.Error.Code);
        Assert.Equal(0, native.AddCalls);
    }

    [Fact]
    public async Task Disabled_user_is_rejected_without_password_validation_or_add()
    {
        var native = new FakeLocalUserNative
        {
            Existing = EnabledUser(flags: NativeUserFlags.AccountDisabled)
        };
        var service = new WindowsLocalUserService(native);

        var result = await service.CheckAsync(
            new LocalCredential("opcuser", "anything"),
            default);

        Assert.False(result.IsSuccess);
        Assert.Equal("user.disabled", result.Error!.Stage);
        Assert.Equal(0, native.ValidateCalls);
        Assert.Equal(0, native.AddCalls);
    }

    [Fact]
    public async Task Missing_user_is_created_once_and_validated()
    {
        var created = EnabledUser();
        var native = new FakeLocalUserNative
        {
            Existing = null,
            Added = created,
            PasswordValid = true
        };
        var service = new WindowsLocalUserService(native);

        var result = await service.CreateAsync(
            new LocalCredential("opcuser", "new-password"),
            default);

        Assert.True(result.IsSuccess);
        Assert.Equal(created.Sid, result.Value!.Sid!.Value.Value);
        Assert.Equal(1, native.AddCalls);
        Assert.Equal(1, native.ValidateCalls);
    }

    private static NativeLocalUser EnabledUser(uint flags = 0) =>
        new("opcuser", "S-1-5-21-1-2-3-1001", flags, uint.MaxValue);

    private sealed class FakeLocalUserNative : ILocalUserNative
    {
        public NativeLocalUser? Existing { get; set; }
        public NativeLocalUser? Added { get; init; }
        public bool PasswordValid { get; init; }
        public int AddCalls { get; private set; }
        public int DeleteCalls { get; private set; }
        public int ValidateCalls { get; private set; }

        public OperationResult<NativeLocalUser?> Get(string userName) =>
            OperationResult<NativeLocalUser?>.Success(Existing);

        public OperationResult<NativeLocalUser> Add(string userName, string password)
        {
            AddCalls++;
            return Added is null
                ? OperationResult<NativeLocalUser>.Failure(new OperationError(
                    "user.create", "test", "未配置测试用户", ErrorConfidence.Confirmed))
                : OperationResult<NativeLocalUser>.Success(Added);
        }

        public OperationResult<bool> Delete(string userName)
        {
            DeleteCalls++;
            Existing = null;
            return OperationResult<bool>.Success(true);
        }

        public OperationResult<bool> ValidatePassword(string userName, string password)
        {
            ValidateCalls++;
            return OperationResult<bool>.Success(PasswordValid);
        }
    }
}

public sealed class AccountCreationFactAttribute : FactAttribute
{
    public AccountCreationFactAttribute()
    {
        if (!OperatingSystem.IsWindows() ||
            System.Environment.GetEnvironmentVariable("DCOMEASY_TEST_LOCAL_ACCOUNT_CREATION") != "1")
            Skip = "Requires an isolated elevated Windows test run with DCOMEASY_TEST_LOCAL_ACCOUNT_CREATION=1.";
    }
}
