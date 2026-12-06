using System;
using System.Collections.Concurrent;
using System.Reflection;
using HarmonyLib;

namespace SoloCoop.Core;

/// <summary>
/// Caches reflection handles (FieldRefAccess delegates and MethodInfo) so hot paths perform zero reflection.
/// </summary>
internal static class ReflectionCache
{
    private static readonly ConcurrentDictionary<(Type, Type, string), Delegate?> FieldRefCache = new();
    private static readonly ConcurrentDictionary<(Type, string), MethodInfo?> MethodCache = new();

    public static FieldInfo? ResolveMatchingField(Type targetType, Type expectedFieldType, string fieldName)
    {
        FieldInfo? field = null;
        for (Type? current = targetType; current != null && field == null; current = current.BaseType)
        {
            field = current.GetField(
                fieldName,
                BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly);
        }

        if (field == null)
        {
            SoloLog.Warn($"ReflectionCache field not found: {targetType.FullName}.{fieldName}");
            return null;
        }

        if (field.FieldType != expectedFieldType)
        {
            SoloLog.Warn($"ReflectionCache field type mismatch on {targetType.FullName}.{fieldName}: actual={field.FieldType.FullName}, requested={expectedFieldType.FullName}");
            return null;
        }

        return field;
    }

    public static AccessTools.FieldRef<TTarget, TField>? GetFieldRef<TTarget, TField>(string fieldName)
        where TTarget : class
    {
        (Type, Type, string) key = (typeof(TTarget), typeof(TField), fieldName);
        Delegate? cached = FieldRefCache.GetOrAdd(key, static k =>
        {
            try
            {
                if (ResolveMatchingField(k.Item1, k.Item2, k.Item3) == null)
                {
                    return null;
                }

                return AccessTools.FieldRefAccess<TTarget, TField>(k.Item3);
            }
            catch (Exception ex)
            {
                SoloLog.Warn($"ReflectionCache failed to bind field {k.Item1.FullName}.{k.Item3}: {ex.Message}");
                return null;
            }
        });

        return cached as AccessTools.FieldRef<TTarget, TField>;
    }

    public static MethodInfo? GetMethod(Type targetType, string methodName, Type[]? paramTypes = null)
    {
        string sig = paramTypes == null
            ? methodName
            : $"{methodName}({string.Join(",", Array.ConvertAll(paramTypes, static t => t.FullName ?? t.Name))})";
        (Type, string) key = (targetType, sig);
        return MethodCache.GetOrAdd(key, _ =>
        {
            MethodInfo? method = AccessTools.Method(targetType, methodName, paramTypes);
            if (method == null)
            {
                SoloLog.Warn($"ReflectionCache failed to bind method {targetType.FullName}.{methodName}");
            }

            return method;
        });
    }

    public static void Clear()
    {
        FieldRefCache.Clear();
        MethodCache.Clear();
    }
}
