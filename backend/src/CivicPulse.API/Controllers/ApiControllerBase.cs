using Asp.Versioning;
using CivicPulse.Application.Common.Messaging;
using Microsoft.AspNetCore.Mvc;

namespace CivicPulse.API.Controllers;

[ApiController]
[ApiVersion("1.0")]
[Produces("application/json")]
public abstract class ApiControllerBase : ControllerBase
{
    protected ISender Sender { get; }

    protected ApiControllerBase(ISender sender)
    {
        Sender = sender;
    }
}
