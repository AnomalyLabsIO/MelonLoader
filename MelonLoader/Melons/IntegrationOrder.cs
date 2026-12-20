#if NET6_0_OR_GREATER
using System;
using System.Collections.Generic;
using System.Linq;

namespace MelonLoader;

internal static class IntegrationOrder
{
    // Edges point from a node to its prerequisites. Tarjan emits components in
    // prerequisite-first order. A dependent of a cycle isn't itself cyclic.
    internal static void Run(Dictionary<string, string[]> graph, Func<string, bool> active, Action<string> start)
    {
        var index = new Dictionary<string, int>();
        var low = new Dictionary<string, int>();
        var stack = new Stack<string>();
        var onStack = new HashSet<string>();
        foreach (string name in graph.Keys.OrderBy(k => k, StringComparer.Ordinal))
            if (!index.ContainsKey(name)) Visit(name);

        void Visit(string name)
        {
            low[name] = index[name] = index.Count;
            stack.Push(name);
            onStack.Add(name);
            foreach (var dependency in graph[name].OrderBy(k => k, StringComparer.Ordinal))
            {
                if (!graph.ContainsKey(dependency)) continue;
                if (!index.ContainsKey(dependency))
                {
                    Visit(dependency);
                    low[name] = Math.Min(low[name], low[dependency]);
                }
                else if (onStack.Contains(dependency))
                    low[name] = Math.Min(low[name], index[dependency]);
            }
            if (low[name] != index[name]) return;

            var group = new List<string>();
            string node;
            do
            {
                node = stack.Pop();
                onStack.Remove(node);
                group.Add(node);
            } while (node != name);

            if (group.Count > 1 || graph[name].Contains(name))
            {
                group.Sort(StringComparer.Ordinal);
                MelonLogger.Warning("Integration cycle " + string.Join(", ", group.Select(n =>
                    $"{n} requires {string.Join(", ", graph[n].Intersect(group))}")));
                return;
            }

            var missing = graph[name].Where(k => !active(k)).ToArray();
            if (missing.Length != 0)
                MelonLogger.Warning($"Blocked integration {name} requires {string.Join(", ", missing)}.");
            else
                start(name);
        }
    }
}
#endif
