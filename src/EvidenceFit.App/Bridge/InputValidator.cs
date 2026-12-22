using System.Collections;
using System.ComponentModel.DataAnnotations;
using System.Reflection;

namespace EvidenceFit.App.Bridge;

/// <summary>
/// Checks a request body's [Required], [Range], [StringLength] and similar attributes, including those of objects
/// inside lists (a workout's exercises and their sets), the way ASP.NET Core's [ApiController] does for the desktop
/// app. The Android app has no ASP.NET Core, so its router calls this before any service runs.
/// </summary>
public static class InputValidator
{
    /// <summary>Errors keyed by property path ("Exercises[0].Sets[1].Reps"); empty when the input is valid.</summary>
    public static Dictionary<string, string[]> Validate(object input)
    {
        var errors = new Dictionary<string, string[]>();
        Walk(input, "", errors, depth: 0);
        return errors;
    }

    private static void Walk(object obj, string prefix, Dictionary<string, string[]> errors, int depth)
    {
        if (depth > 8) return; // request bodies are shallow; this only guards against cycles

        var results = new List<ValidationResult>();
        Validator.TryValidateObject(obj, new ValidationContext(obj), results, validateAllProperties: true);
        foreach (var r in results)
        {
            var members = r.MemberNames.Any() ? r.MemberNames : [""];
            foreach (var m in members)
            {
                var key = prefix + m;
                errors[key] = [.. errors.GetValueOrDefault(key, []), r.ErrorMessage ?? "Invalid value."];
            }
        }

        // Nested request objects: only our own input classes, never strings or domain types.
        foreach (var prop in obj.GetType().GetProperties(BindingFlags.Public | BindingFlags.Instance))
        {
            if (prop.GetIndexParameters().Length > 0) continue;
            var value = prop.GetValue(obj);
            if (value is null or string) continue;
            if (value is IEnumerable list and not IDictionary)
            {
                var i = 0;
                foreach (var item in list)
                {
                    if (item is not null && IsInput(item.GetType()))
                        Walk(item, $"{prefix}{prop.Name}[{i}].", errors, depth + 1);
                    i++;
                }
            }
            else if (IsInput(value.GetType()))
            {
                Walk(value, $"{prefix}{prop.Name}.", errors, depth + 1);
            }
        }
    }

    private static bool IsInput(Type t) => t.IsClass && t.Namespace == typeof(Contracts.ProfileInput).Namespace;
}
