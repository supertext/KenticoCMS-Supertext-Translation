using System.Reflection;

using CMS.ContentEngine.Internal;
using CMS.FormEngine;

namespace Supertext.Kentico.Xperience.Translation.Services;

/// <summary>
/// Calls into Xperience APIs whose signature changed between 31.x refreshes. The package is compiled against
/// 31.0.0, and a method that gained a parameter (even an optional one) no longer binds on a newer refresh
/// (MissingMethodException), so these are looked up once at runtime. scripts/check-xperience-api.sh finds such
/// changes; see docs/DEVELOPER.md → Xperience versions.
/// </summary>
internal static class XperienceCompat
{
    // 31.0: ConvertToSystemType(FormFieldInfo, object); 31.11: ConvertToSystemType(FormFieldInfo, object, bool nullIfDefault = false).
    private static readonly MethodInfo ConvertToSystemTypeMethod = typeof(ContentItemDataConverter)
        .GetMethods(BindingFlags.Public | BindingFlags.Static)
        .Where(m => m.Name == "ConvertToSystemType")
        .Where(m => m.GetParameters() is var p && p.Length >= 2 && p[0].ParameterType == typeof(FormFieldInfo) && p[1].ParameterType == typeof(object)
            && p.Skip(2).All(x => x.HasDefaultValue))
        .OrderBy(m => m.GetParameters().Length)
        .First();

    /// <summary>Converts a stored field value to its .NET type, as Xperience's own content item editing does.</summary>
    public static object? ConvertToSystemType(FormFieldInfo field, object? value)
    {
        var parameters = ConvertToSystemTypeMethod.GetParameters();
        var arguments = new object?[parameters.Length];
        arguments[0] = field;
        arguments[1] = value;
        for (var i = 2; i < parameters.Length; i++)
        {
            arguments[i] = parameters[i].DefaultValue;
        }
        try
        {
            return ConvertToSystemTypeMethod.Invoke(null, arguments);
        }
        catch (TargetInvocationException e) when (e.InnerException is not null)
        {
            System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(e.InnerException).Throw();
            throw;
        }
    }
}
