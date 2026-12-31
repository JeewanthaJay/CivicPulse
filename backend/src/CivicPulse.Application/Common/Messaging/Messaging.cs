using FluentValidation;
using FluentValidation.Results;
using Microsoft.Extensions.DependencyInjection;

namespace CivicPulse.Application.Common.Messaging;

/// <summary>Marker for a request handled by a single handler.</summary>
public interface IRequest<TResponse>
{
}

/// <summary>Marker for a state-changing request.</summary>
public interface ICommand<TResponse> : IRequest<TResponse>
{
}

/// <summary>Marker for a read-only request.</summary>
public interface IQuery<TResponse> : IRequest<TResponse>
{
}

public interface IRequestHandler<in TRequest, TResponse>
    where TRequest : IRequest<TResponse>
{
    Task<TResponse> Handle(TRequest request, CancellationToken cancellationToken);
}

public interface ISender
{
    Task<TResponse> Send<TResponse>(IRequest<TResponse> request, CancellationToken cancellationToken = default);
}

/// <summary>
/// Minimal in-process CQRS dispatcher: runs every registered FluentValidation validator for the request
/// and then invokes exactly one handler. Keeps controllers free of business logic without an external mediator dependency.
/// </summary>
public sealed class Sender(IServiceProvider serviceProvider) : ISender
{
    public async Task<TResponse> Send<TResponse>(IRequest<TResponse> request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var requestType = request.GetType();

        var validatorType = typeof(IValidator<>).MakeGenericType(requestType);
        var validators = serviceProvider.GetServices(validatorType).OfType<IValidator>().ToList();
        if (validators.Count > 0)
        {
            var context = new ValidationContext<object>(request);
            var failures = new List<ValidationFailure>();
            foreach (var validator in validators)
            {
                var result = await validator.ValidateAsync(context, cancellationToken);
                failures.AddRange(result.Errors);
            }

            if (failures.Count > 0)
            {
                throw new ValidationException(failures);
            }
        }

        var handlerType = typeof(IRequestHandler<,>).MakeGenericType(requestType, typeof(TResponse));
        var handler = serviceProvider.GetService(handlerType)
                      ?? throw new InvalidOperationException($"No handler is registered for request '{requestType.Name}'.");

        return await ((dynamic)handler).Handle((dynamic)request, cancellationToken);
    }
}
