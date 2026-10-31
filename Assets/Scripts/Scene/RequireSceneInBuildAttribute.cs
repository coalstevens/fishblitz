using System;

/// <summary>
/// Marks a SceneReference (or a containing list/field) as a runtime loading
/// destination. Lookup-only scene references do not need this attribute.
/// </summary>
[AttributeUsage(AttributeTargets.Field)]
public sealed class RequireSceneInBuildAttribute : Attribute
{
}
