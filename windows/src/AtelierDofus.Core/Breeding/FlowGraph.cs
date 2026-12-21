namespace AtelierDofus.Core.Breeding;

internal sealed class PlannerException(string message) : Exception(message);

internal enum NegativeCycle
{
    Stops,
    Throws,
}

internal sealed class FlowGraph
{
    private readonly List<int> targets = [];
    private readonly List<double> capacities = [];
    private readonly List<double> costs = [];
    private readonly List<int> nexts = [];
    private readonly int[] heads;

    public FlowGraph(int nodeCount)
    {
        heads = new int[nodeCount];
        Array.Fill(heads, -1);
    }

    public int AddEdge(int from, int to, double capacity, double cost)
    {
        var edge = targets.Count;
        AddHalf(from, to, capacity, cost);
        AddHalf(to, from, 0, -cost);
        return edge;
    }

    public double FlowOn(int edge) => capacities[edge + 1];

    public void Augment(int source, int sink, Func<double, bool> acceptPath, int maxRounds, double relaxTolerance, NegativeCycle onNegativeCycle, CancellationToken cancellation)
    {
        var nodeCount = heads.Length;
        var distance = new double[nodeCount];
        var isQueued = new bool[nodeCount];
        var via = new int[nodeCount];
        var enqueued = new int[nodeCount];
        var mostVisits = nodeCount + (onNegativeCycle == NegativeCycle.Throws ? 2 : 1);
        var queue = new List<int>();

        for (var round = 0; round < maxRounds; round++)
        {
            cancellation.ThrowIfCancellationRequested();
            Array.Fill(distance, double.PositiveInfinity);
            Array.Fill(via, -1);
            Array.Clear(isQueued);
            Array.Clear(enqueued);
            distance[source] = 0;
            isQueued[source] = true;
            queue.Clear();
            queue.Add(source);
            for (var index = 0; index < queue.Count; index++)
            {
                var node = queue[index];
                isQueued[node] = false;
                for (var edge = heads[node]; edge != -1; edge = nexts[edge])
                {
                    if (capacities[edge] <= 0) continue;
                    var target = targets[edge];
                    var candidate = distance[node] + costs[edge];
                    if (!(candidate < distance[target] - relaxTolerance)) continue;
                    distance[target] = candidate;
                    via[target] = edge;
                    if (isQueued[target]) continue;
                    isQueued[target] = true;
                    queue.Add(target);
                    if (++enqueued[target] <= mostVisits) continue;
                    if (onNegativeCycle == NegativeCycle.Throws) throw new PlannerException("cycle négatif");
                    return;
                }
            }
            if (!acceptPath(distance[sink])) return;

            var bottleneck = double.PositiveInfinity;
            var length = 0;
            for (var node = sink; node != source; node = targets[via[node] ^ 1])
            {
                if (via[node] < 0 || ++length > nodeCount) return;
                bottleneck = Math.Min(bottleneck, capacities[via[node]]);
            }
            if (!(bottleneck > 0) || !double.IsFinite(bottleneck)) return;
            for (var node = sink; node != source; node = targets[via[node] ^ 1])
            {
                capacities[via[node]] -= bottleneck;
                capacities[via[node] ^ 1] += bottleneck;
            }
        }
    }

    private void AddHalf(int from, int to, double capacity, double cost)
    {
        targets.Add(to);
        capacities.Add(capacity);
        costs.Add(cost);
        nexts.Add(heads[from]);
        heads[from] = targets.Count - 1;
    }
}
