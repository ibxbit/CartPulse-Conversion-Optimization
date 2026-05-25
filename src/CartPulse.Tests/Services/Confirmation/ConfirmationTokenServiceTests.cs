using CartPulse.Api.Services.Confirmation;
using Xunit;

namespace CartPulse.Tests.Services.Confirmation;

public class ConfirmationTokenServiceTests
{
    [Fact]
    public void Issue_And_Validate_RoundTrips()
    {
        var svc = new ConfirmationTokenService();
        var user = Guid.NewGuid();
        var issued = svc.Issue(user, "ops.delete");

        var ok = svc.Validate(issued.Token, user, "ops.delete", consume: true);
        Assert.Equal(ConfirmationValidationStatus.Valid, ok.Status);

        // Token is single-use
        var again = svc.Validate(issued.Token, user, "ops.delete", consume: true);
        Assert.Equal(ConfirmationValidationStatus.Unknown, again.Status);
    }

    [Fact]
    public void Validate_RejectsMissingTokens()
    {
        var svc = new ConfirmationTokenService();
        var r = svc.Validate(null, Guid.NewGuid(), "x", consume: false);
        Assert.Equal(ConfirmationValidationStatus.Missing, r.Status);
    }

    [Fact]
    public void Validate_RejectsUserMismatch()
    {
        var svc = new ConfirmationTokenService();
        var issued = svc.Issue(Guid.NewGuid(), "rules.bulk-delete");
        var r = svc.Validate(issued.Token, Guid.NewGuid(), "rules.bulk-delete", consume: false);
        Assert.Equal(ConfirmationValidationStatus.UserMismatch, r.Status);
    }

    [Fact]
    public void Validate_RejectsActionMismatch()
    {
        var svc = new ConfirmationTokenService();
        var user = Guid.NewGuid();
        var issued = svc.Issue(user, "intended");
        var r = svc.Validate(issued.Token, user, "different", consume: false);
        Assert.Equal(ConfirmationValidationStatus.ActionMismatch, r.Status);
    }

    [Fact]
    public void Cancel_RemovesToken()
    {
        var svc = new ConfirmationTokenService();
        var user = Guid.NewGuid();
        var issued = svc.Issue(user, "abc");
        var cancel = svc.Cancel(issued.Token);
        Assert.True(cancel.Cancelled);
        Assert.Equal("abc", cancel.ActionSignature);
    }
}
