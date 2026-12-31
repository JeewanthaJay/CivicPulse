using System.Reflection;
using CivicPulse.Application.Common.Messaging;
using CivicPulse.Application.Common.Security;
using CivicPulse.Application.Common.Services;
using CivicPulse.Application.Features.Assignments;
using CivicPulse.Application.Features.Auth;
using FluentValidation;
using Microsoft.Extensions.DependencyInjection;

namespace CivicPulse.Application;

public static class DependencyInjection
{
    public static IServiceCollection AddApplication(this IServiceCollection services)
    {
        var assembly = Assembly.GetExecutingAssembly();

        services.AddValidatorsFromAssembly(assembly, includeInternalTypes: true);

        // Register every IRequestHandler<,> implementation in this assembly as scoped.
        foreach (var implementationType in assembly.GetTypes().Where(type => type is { IsClass: true, IsAbstract: false, IsGenericTypeDefinition: false }))
        {
            var handlerInterfaces = implementationType.GetInterfaces()
                .Where(@interface => @interface.IsGenericType && @interface.GetGenericTypeDefinition() == typeof(IRequestHandler<,>));

            foreach (var handlerInterface in handlerInterfaces)
            {
                services.AddScoped(handlerInterface, implementationType);
            }
        }

        services.AddScoped<ISender, Sender>();
        services.AddScoped<NotificationService>();
        services.AddScoped<AuditService>();
        services.AddScoped<DuplicateDetectionService>();
        services.AddScoped<IssueViewerProvider>();
        services.AddScoped<UserProfileLoader>();
        services.AddScoped<AuthTokenIssuer>();
        services.AddScoped<AssignmentTargetResolver>();

        return services;
    }
}
