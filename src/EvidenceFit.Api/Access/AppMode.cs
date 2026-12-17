using System.Reflection;
using Microsoft.AspNetCore.Mvc.ApplicationParts;
using Microsoft.AspNetCore.Mvc.Controllers;

namespace EvidenceFit.Api.Access;

/// <summary>
/// Which host the API is running in (ADR-020, ADR-022). There are no user accounts in either: personal data lives
/// on the device, and the person at the computer owns every profile on it (<see cref="Infrastructure.Stores.Local.LocalOwner"/>).
/// </summary>
public enum AppMode
{
    /// <summary>
    /// The developer's evidence workbench (EvidenceFit.Api, run from Visual Studio): evidence in MongoDB with the
    /// Developer page for editing it, plus the full app for trying changes with test profiles. Only on this PC.
    /// </summary>
    Developer,

    /// <summary>The installed app (EvidenceFit.Desktop): read-only evidence shipped with the app, its own window.</summary>
    Desktop,
}

/// <summary>The current mode, injectable (an enum cannot be registered as a service on its own).</summary>
public sealed record HostMode(AppMode Mode);

/// <summary>A controller that exists only in the developer's workbench (the Developer page).</summary>
[AttributeUsage(AttributeTargets.Class)]
public sealed class DeveloperOnlyAttribute : Attribute;

/// <summary>A controller that exists only in the installed app.</summary>
[AttributeUsage(AttributeTargets.Class)]
public sealed class DesktopOnlyAttribute : Attribute;

/// <summary>Removes the controllers that do not belong to the current mode, so their routes do not exist at all.</summary>
public sealed class ModeControllerFilter(AppMode mode) : IApplicationFeatureProvider<ControllerFeature>
{
    public void PopulateFeature(IEnumerable<ApplicationPart> parts, ControllerFeature feature)
    {
        var excluded = mode == AppMode.Desktop ? typeof(DeveloperOnlyAttribute) : typeof(DesktopOnlyAttribute);
        foreach (var c in feature.Controllers.Where(c => c.GetCustomAttribute(excluded) is not null).ToList())
            feature.Controllers.Remove(c);
    }
}
