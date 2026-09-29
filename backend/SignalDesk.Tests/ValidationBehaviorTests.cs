using FluentValidation;
using SignalDesk.Application.Common.Behaviors;
using ValidationException = SignalDesk.Application.Common.Exceptions.ValidationException;

namespace SignalDesk.Tests;

public class ValidationBehaviorTests
{
    [Fact]
    public async Task Handle_WhenRequestIsInvalid_ThrowsApplicationValidationExceptionWithoutCallingHandler()
    {
        var behavior = new ValidationBehavior<SampleRequest, string>([new SampleValidator()]);
        var handlerCalled = false;

        var exception = await Assert.ThrowsAsync<ValidationException>(() => behavior.Handle(
            new SampleRequest(string.Empty),
            _ =>
            {
                handlerCalled = true;
                return Task.FromResult("handled");
            },
            CancellationToken.None));

        Assert.False(handlerCalled);
        Assert.Contains("Value", exception.Errors.Keys);
    }

    private sealed record SampleRequest(string Value);

    private sealed class SampleValidator : AbstractValidator<SampleRequest>
    {
        public SampleValidator()
        {
            RuleFor(request => request.Value).NotEmpty();
        }
    }
}
