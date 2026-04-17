// JPSPathfinder.cs - FAZA 1: FUNDAMENT
// Jump Point Search implementation using IPathfinder interface

using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Jump Point Search pathfinding algorithm.
/// Optimized A* variant that skips symmetric paths.
/// Best for open maps with large obstacle-free areas.
/// </summary>
public class JPSPathfinder : IPathfinder
{
    public string Name => "JPS";

    private struct Node
    {
        public Vector2Int Position;
        public Vector2Int Parent;
        public float G;
        public float H;
        public float F => G + H;
    }

    private NodeHeap openSet;
    private HashSet<Vector2Int> closedSet;
    private Dictionary<Vector2Int, Node> nodeInfo;
    private IPathfindingGrid currentGrid;

    public JPSPathfinder()
    {
        openSet = new NodeHeap();
        closedSet = new HashSet<Vector2Int>();
        nodeInfo = new Dictionary<Vector2Int, Node>();
    }

    public void Reset()
    {
        openSet.Clear();
        closedSet.Clear();
        nodeInfo.Clear();
    }

    public List<Vector2Int> FindPath(Vector2Int start, Vector2Int goal, IPathfindingGrid grid)
    {
        Reset();
        currentGrid = grid;

        Node startNode = new Node
        {
            Position = start,
            Parent = new Vector2Int(-1, -1),
            G = 0,
            H = Heuristic(start, goal)
        };

        openSet.Push(startNode);
        nodeInfo[start] = startNode;

        int iterations = 0;
        int maxIterations = grid.Width * grid.Height * 2;

        while (openSet.Count > 0 && iterations < maxIterations)
        {
            iterations++;

            Node current = openSet.Pop();

            if (current.Position == goal)
            {
                return ReconstructPath(start, goal);
            }

            closedSet.Add(current.Position);

            List<Vector2Int> successors = IdentifySuccessors(current, goal);

            foreach (Vector2Int jp in successors)
            {
                if (closedSet.Contains(jp)) continue;

                float dist = Vector2Int.Distance(current.Position, jp);
                float tentativeG = current.G + dist;

                bool isNew = !nodeInfo.ContainsKey(jp);

                if (isNew || tentativeG < nodeInfo[jp].G)
                {
                    Node jpNode = new Node
                    {
                        Position = jp,
                        Parent = current.Position,
                        G = tentativeG,
                        H = Heuristic(jp, goal)
                    };

                    nodeInfo[jp] = jpNode;

                    if (isNew)
                        openSet.Push(jpNode);
                }
            }
        }

        return null;
    }

    private List<Vector2Int> IdentifySuccessors(Node current, Vector2Int goal)
    {
        List<Vector2Int> successors = new List<Vector2Int>();
        List<Vector2Int> neighbors = GetJPSNeighbors(current.Position, current.Parent);

        foreach (var neighbor in neighbors)
        {
            Vector2Int dir = neighbor - current.Position;
            Vector2Int jumpPoint = Jump(current.Position, dir, goal, 0);

            if (jumpPoint.x != -1)
            {
                successors.Add(jumpPoint);
            }
        }

        return successors;
    }

    private List<Vector2Int> GetJPSNeighbors(Vector2Int pos, Vector2Int parent)
    {
        List<Vector2Int> neighbors = new List<Vector2Int>();

        if (parent.x == -1)
        {
            // Start node - return all walkable neighbors
            Vector2Int[] allDirs =
            {
                new Vector2Int(0, 1), new Vector2Int(1, 0),
                new Vector2Int(0, -1), new Vector2Int(-1, 0),
                new Vector2Int(1, 1), new Vector2Int(1, -1),
                new Vector2Int(-1, -1), new Vector2Int(-1, 1)
            };

            foreach (var dir in allDirs)
            {
                Vector2Int next = pos + dir;
                if (currentGrid.IsWalkable(next) && CanMoveDiagonally(pos, dir))
                {
                    neighbors.Add(next);
                }
            }
            return neighbors;
        }

        Vector2Int direction = new Vector2Int(
            Mathf.Clamp(pos.x - parent.x, -1, 1),
            Mathf.Clamp(pos.y - parent.y, -1, 1)
        );

        if (direction.x != 0 && direction.y != 0)
        {
            // Diagonal movement
            if (currentGrid.IsWalkable(pos + new Vector2Int(0, direction.y)))
                neighbors.Add(pos + new Vector2Int(0, direction.y));

            if (currentGrid.IsWalkable(pos + new Vector2Int(direction.x, 0)))
                neighbors.Add(pos + new Vector2Int(direction.x, 0));

            if (currentGrid.IsWalkable(pos + direction) && CanMoveDiagonally(pos, direction))
                neighbors.Add(pos + direction);

            // Forced neighbors
            if (!currentGrid.IsWalkable(pos + new Vector2Int(-direction.x, 0)) &&
                currentGrid.IsWalkable(pos + new Vector2Int(-direction.x, direction.y)) &&
                CanMoveDiagonally(pos, new Vector2Int(-direction.x, direction.y)))
                neighbors.Add(pos + new Vector2Int(-direction.x, direction.y));

            if (!currentGrid.IsWalkable(pos + new Vector2Int(0, -direction.y)) &&
                currentGrid.IsWalkable(pos + new Vector2Int(direction.x, -direction.y)) &&
                CanMoveDiagonally(pos, new Vector2Int(direction.x, -direction.y)))
                neighbors.Add(pos + new Vector2Int(direction.x, -direction.y));
        }
        else
        {
            // Cardinal movement
            if (currentGrid.IsWalkable(pos + direction))
                neighbors.Add(pos + direction);

            if (direction.x != 0)
            {
                if (!currentGrid.IsWalkable(pos + new Vector2Int(0, 1)) &&
                    currentGrid.IsWalkable(pos + new Vector2Int(direction.x, 1)) &&
                    CanMoveDiagonally(pos, new Vector2Int(direction.x, 1)))
                    neighbors.Add(pos + new Vector2Int(direction.x, 1));

                if (!currentGrid.IsWalkable(pos + new Vector2Int(0, -1)) &&
                    currentGrid.IsWalkable(pos + new Vector2Int(direction.x, -1)) &&
                    CanMoveDiagonally(pos, new Vector2Int(direction.x, -1)))
                    neighbors.Add(pos + new Vector2Int(direction.x, -1));
            }
            else
            {
                if (!currentGrid.IsWalkable(pos + new Vector2Int(1, 0)) &&
                    currentGrid.IsWalkable(pos + new Vector2Int(1, direction.y)) &&
                    CanMoveDiagonally(pos, new Vector2Int(1, direction.y)))
                    neighbors.Add(pos + new Vector2Int(1, direction.y));

                if (!currentGrid.IsWalkable(pos + new Vector2Int(-1, 0)) &&
                    currentGrid.IsWalkable(pos + new Vector2Int(-1, direction.y)) &&
                    CanMoveDiagonally(pos, new Vector2Int(-1, direction.y)))
                    neighbors.Add(pos + new Vector2Int(-1, direction.y));
            }
        }

        return neighbors;
    }

    private Vector2Int Jump(Vector2Int current, Vector2Int dir, Vector2Int goal, int depth)
    {
        if (depth > 100) return new Vector2Int(-1, -1);

        Vector2Int next = current + dir;

        if (!currentGrid.IsWalkable(next)) return new Vector2Int(-1, -1);

        if (dir.x != 0 && dir.y != 0)
        {
            if (!CanMoveDiagonally(current, dir))
                return new Vector2Int(-1, -1);
        }

        if (next == goal) return next;

        // Check for forced neighbors
        if (dir.x != 0 && dir.y != 0)
        {
            if ((!currentGrid.IsWalkable(next + new Vector2Int(-dir.x, 0)) &&
                 currentGrid.IsWalkable(next + new Vector2Int(-dir.x, dir.y))) ||
                (!currentGrid.IsWalkable(next + new Vector2Int(0, -dir.y)) &&
                 currentGrid.IsWalkable(next + new Vector2Int(dir.x, -dir.y))))
            {
                return next;
            }

            if (Jump(next, new Vector2Int(dir.x, 0), goal, depth + 1).x != -1 ||
                Jump(next, new Vector2Int(0, dir.y), goal, depth + 1).x != -1)
            {
                return next;
            }
        }
        else
        {
            if (dir.x != 0)
            {
                if ((!currentGrid.IsWalkable(next + new Vector2Int(0, 1)) &&
                     currentGrid.IsWalkable(next + new Vector2Int(dir.x, 1))) ||
                    (!currentGrid.IsWalkable(next + new Vector2Int(0, -1)) &&
                     currentGrid.IsWalkable(next + new Vector2Int(dir.x, -1))))
                {
                    return next;
                }
            }
            else
            {
                if ((!currentGrid.IsWalkable(next + new Vector2Int(1, 0)) &&
                     currentGrid.IsWalkable(next + new Vector2Int(1, dir.y))) ||
                    (!currentGrid.IsWalkable(next + new Vector2Int(-1, 0)) &&
                     currentGrid.IsWalkable(next + new Vector2Int(-1, dir.y))))
                {
                    return next;
                }
            }
        }

        return Jump(next, dir, goal, depth + 1);
    }

    private bool CanMoveDiagonally(Vector2Int current, Vector2Int dir)
    {
        if (dir.x == 0 || dir.y == 0) return true;

        bool horizontalFree = currentGrid.IsWalkable(current + new Vector2Int(dir.x, 0));
        bool verticalFree = currentGrid.IsWalkable(current + new Vector2Int(0, dir.y));

        return horizontalFree || verticalFree;
    }

    private float Heuristic(Vector2Int a, Vector2Int b)
    {
        return Mathf.Abs(a.x - b.x) + Mathf.Abs(a.y - b.y);
    }

    private List<Vector2Int> ReconstructPath(Vector2Int start, Vector2Int goal)
    {
        var path = new List<Vector2Int>();
        Vector2Int current = goal;
        int safety = 0;

        while (current != start && safety < 10000)
        {
            safety++;
            path.Add(current);

            if (!nodeInfo.ContainsKey(current)) break;

            Vector2Int parent = nodeInfo[current].Parent;

            // Interpolate between jump points
            if (parent.x >= 0)
            {
                Vector2Int diff = parent - current;
                int steps = Mathf.Max(Mathf.Abs(diff.x), Mathf.Abs(diff.y));

                if (steps > 1)
                {
                    Vector2Int stepDir = new Vector2Int(
                        diff.x != 0 ? (int)Mathf.Sign(diff.x) : 0,
                        diff.y != 0 ? (int)Mathf.Sign(diff.y) : 0
                    );

                    Vector2Int interp = current + stepDir;
                    int interpSafety = 0;

                    while (interp != parent && interpSafety < steps)
                    {
                        interpSafety++;
                        path.Add(interp);
                        interp = interp + stepDir;
                    }
                }
            }

            current = parent;
        }

        path.Add(start);
        path.Reverse();
        return path;
    }

    // ===== MIN-HEAP PRIORITY QUEUE =====
    private class NodeHeap
    {
        private List<Node> heap = new List<Node>();

        public int Count => heap.Count;

        public void Clear() => heap.Clear();

        public void Push(Node node)
        {
            heap.Add(node);
            HeapifyUp(heap.Count - 1);
        }

        public Node Pop()
        {
            if (heap.Count == 0)
                throw new System.InvalidOperationException("Heap is empty");

            Node min = heap[0];
            heap[0] = heap[heap.Count - 1];
            heap.RemoveAt(heap.Count - 1);

            if (heap.Count > 0)
                HeapifyDown(0);

            return min;
        }

        private void HeapifyUp(int index)
        {
            while (index > 0)
            {
                int parentIndex = (index - 1) / 2;
                if (heap[index].F >= heap[parentIndex].F) break;

                Swap(index, parentIndex);
                index = parentIndex;
            }
        }

        private void HeapifyDown(int index)
        {
            while (true)
            {
                int smallest = index;
                int leftChild = 2 * index + 1;
                int rightChild = 2 * index + 2;

                if (leftChild < heap.Count && heap[leftChild].F < heap[smallest].F)
                    smallest = leftChild;

                if (rightChild < heap.Count && heap[rightChild].F < heap[smallest].F)
                    smallest = rightChild;

                if (smallest == index) break;

                Swap(index, smallest);
                index = smallest;
            }
        }

        private void Swap(int i, int j)
        {
            Node temp = heap[i];
            heap[i] = heap[j];
            heap[j] = temp;
        }
    }
}