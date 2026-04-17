// AStarPathfinder.cs - FAZA 1: FUNDAMENT
// A* implementation using IPathfinder interface

using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// A* pathfinding algorithm with min-heap priority queue.
/// Optimal for weighted graphs with good heuristic.
/// </summary>
public class AStarPathfinder : IPathfinder
{
    public string Name => "A*";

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

    public AStarPathfinder()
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

            foreach (Vector2Int neighbor in grid.GetNeighbors(current.Position))
            {
                if (closedSet.Contains(neighbor)) continue;

                float moveCost = grid.GetMovementCost(current.Position, neighbor);
                float tentativeG = current.G + moveCost;

                bool isNew = !nodeInfo.ContainsKey(neighbor);

                if (isNew || tentativeG < nodeInfo[neighbor].G)
                {
                    Node neighborNode = new Node
                    {
                        Position = neighbor,
                        Parent = current.Position,
                        G = tentativeG,
                        H = Heuristic(neighbor, goal)
                    };

                    nodeInfo[neighbor] = neighborNode;

                    if (isNew)
                    {
                        openSet.Push(neighborNode);
                    }
                }
            }
        }

        return null; // No path found
    }

    private float Heuristic(Vector2Int a, Vector2Int b)
    {
        // Manhattan distance (admissible for 4-directional movement)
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
            current = nodeInfo[current].Parent;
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