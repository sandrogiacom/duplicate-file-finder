namespace DuplicateFileFinder.Services;

/// <summary>BK-tree for fast Hamming-distance nearest neighbour searches over 64-bit hashes.</summary>
public sealed class BkTree
{
    private sealed class Node
    {
        public ulong Key;
        public int Index;
        public readonly Dictionary<int, Node> Children = new();
    }

    private Node? _root;

    public int Count { get; private set; }

    public void Add(ulong key, int index)
    {
        Count++;
        if (_root is null)
        {
            _root = new Node { Key = key, Index = index };
            return;
        }

        Node current = _root;
        while (true)
        {
            int distance = ImageMath.Hamming(key, current.Key);
            if (!current.Children.TryGetValue(distance, out Node? child))
            {
                current.Children[distance] = new Node { Key = key, Index = index };
                return;
            }
            current = child;
        }
    }

    /// <summary>Adds all stored indices whose hash is within <paramref name="maxDistance"/> of <paramref name="key"/>.</summary>
    public void Query(ulong key, int maxDistance, List<int> results)
    {
        if (_root is null || maxDistance < 0) return;
        QueryNode(_root, key, maxDistance, results);
    }

    private static void QueryNode(Node node, ulong key, int maxDistance, List<int> results)
    {
        int distance = ImageMath.Hamming(key, node.Key);
        if (distance <= maxDistance) results.Add(node.Index);

        int low = distance - maxDistance;
        int high = distance + maxDistance;
        foreach (var child in node.Children)
        {
            if (child.Key >= low && child.Key <= high) QueryNode(child.Value, key, maxDistance, results);
        }
    }
}

/// <summary>Disjoint-set structure used to build similarity clusters.</summary>
public sealed class UnionFind
{
    private readonly int[] _parent;
    private readonly byte[] _rank;

    public UnionFind(int count)
    {
        _parent = new int[count];
        _rank = new byte[count];
        for (int i = 0; i < count; i++) _parent[i] = i;
    }

    public int Find(int x)
    {
        while (_parent[x] != x)
        {
            _parent[x] = _parent[_parent[x]];
            x = _parent[x];
        }
        return x;
    }

    public void Union(int a, int b)
    {
        int ra = Find(a);
        int rb = Find(b);
        if (ra == rb) return;
        if (_rank[ra] < _rank[rb]) (ra, rb) = (rb, ra);
        _parent[rb] = ra;
        if (_rank[ra] == _rank[rb]) _rank[ra]++;
    }
}
