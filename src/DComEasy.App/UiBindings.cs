using System.Runtime.CompilerServices;
using DComEasy.Core.Localization;

namespace DComEasy.App;

/// <summary>Explicit resource bindings. Never infers translations from displayed or user-entered text.</summary>
internal static class UiBindings
{
    private sealed class BindingSet
    {
        internal readonly Dictionary<string, Action> Values = new(StringComparer.Ordinal);
    }

    private static readonly ConditionalWeakTable<object, BindingSet> Bindings = new();
    private static readonly List<WeakReference<object>> Targets = [];

    static UiBindings() => UiText.Changed += Refresh;

    internal static T Bind<T>(T target, string property, Func<string> text) where T : class
        => BindAction(target, property, () => Set(target, property, text()));

    internal static T BindAction<T>(T target, string key, Action update) where T : class
    {
        if (!Bindings.TryGetValue(target, out var set))
        {
            set = new BindingSet();
            Bindings.Add(target, set);
            Targets.Add(new WeakReference<object>(target));
        }
        set.Values[key] = update;
        update();
        return target;
    }

    internal static void Forget(object target, string property)
    {
        if (Bindings.TryGetValue(target, out var set)) set.Values.Remove(property);
    }

    private static void Set(object target, string property, string text)
    {
        if (target is Control { IsDisposed: true }) return;
        var info = target.GetType().GetProperty(property)
            ?? throw new ArgumentException($"Unknown UI property: {property}", nameof(property));
        info.SetValue(target, text);
    }

    private static void Refresh()
    {
        for (var index = Targets.Count - 1; index >= 0; index--)
        {
            if (!Targets[index].TryGetTarget(out var target) || target is Control { IsDisposed: true })
            {
                Targets.RemoveAt(index);
                continue;
            }
            if (!Bindings.TryGetValue(target, out var set)) continue;
            foreach (var update in set.Values.Values.ToArray()) update();
        }
    }
}
