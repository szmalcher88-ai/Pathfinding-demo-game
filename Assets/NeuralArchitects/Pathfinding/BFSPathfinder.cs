// BFSPathfinder.cs - Phase 1: Pathfinding Foundation
// BFS adapted from framework for multi-layer grid

using System.Runtime.CompilerServices;
using Unity.Collections;

namespace NeuralArchitects
{
    /// <summary>
    /// Breadth-First Search for multi-layer grids.
    /// Optimal for short distances where all moves have equal cost.
    /// Adapted from framework BFSPathfinder with GridCoord support.
    /// </summary>
    public class BFSPathfinder : IPathfinder
    {
        // ===== INTERFACE =====

        public string Name { get { return "BFS"; } }
        public int LastNodesExpanded { get; private set; }

        // ===== INTERNAL STATE =====

        private const int MAX_NEIGHBORS = 6;

        private NativeQueue<int> _queue;
        private NativeHashMap<int, int> _cameFrom; // flatIndex -> parentFlatIndex
        private NativeList<GridCoord> _neighbors;
        private bool _allocated;
        private int _capacity;

        // ===== LIFECYCLE =====

        /// <summary>
        /// Create a BFS pathfinder with pre-allocated containers.
        /// </summary>
        public BFSPathfinder(int initialCapacity = 4096)
        {
            _capacity = initialCapacity;
            AllocateContainers();
        }

        private void AllocateContainers()
        {
            if (_allocated) DisposeContainers();

            _queue = new NativeQueue<int>(Allocator.Persistent);
            _cameFrom = new NativeHashMap<int, int>(_capacity, Allocator.Persistent);
            _neighbors = new NativeList<GridCoord>(MAX_NEIGHBORS, Allocator.Persistent);
            _allocated = true;
        }

        private void DisposeContainers()
        {
            if (!_allocated) return;
            if (_queue.IsCreated) _queue.Dispose();
            if (_cameFrom.IsCreated) _cameFrom.Dispose();
            if (_neighbors.IsCreated) _neighbors.Dispose();
            _allocated = false;
        }

        /// <summary>
        /// Dispose pre-allocated containers.
        /// </summary>
        public void Dispose()
        {
            DisposeContainers();
        }

        // ===== RESET =====

        public void Reset()
        {
            if (!_allocated) return;
            _queue.Clear();
            _cameFrom.Clear();
            _neighbors.Clear();
            LastNodesExpanded = 0;
        }

        // ===== PATHFINDING =====

        public bool FindPath(GridCoord start, GridCoord goal, SharedGrid grid,
            ref NativeList<GridCoord> path, PathfindingConfig config)
        {
            Reset();
            path.Clear();

            if (!grid.IsWalkable(start) || !grid.IsWalkable(goal))
            {
                LastNodesExpanded = 0;
                return false;
            }

            int startIdx = grid.ToFlatIndex(start);
            int goalIdx = grid.ToFlatIndex(goal);

            // Trivial case
            if (startIdx == goalIdx)
            {
                path.Add(start);
                LastNodesExpanded = 0;
                return true;
            }

            _queue.Enqueue(startIdx);
            _cameFrom.Add(startIdx, -1);

            int nodesExpanded = 0;

            while (_queue.Count > 0 && nodesExpanded < config.MaxNodes)
            {
                int currentIdx = _queue.Dequeue();
                nodesExpanded++;

                if (currentIdx == goalIdx)
                {
                    LastNodesExpanded = nodesExpanded;
                    ReconstructPath(startIdx, goalIdx, grid, ref path);
                    return true;
                }

                GridCoord currentCoord = grid.FromFlatIndex(currentIdx);
                grid.GetNeighbors(currentCoord, ref _neighbors);

                for (int i = 0; i < _neighbors.Length; i++)
                {
                    int neighborIdx = grid.ToFlatIndex(_neighbors[i]);

                    if (!_cameFrom.ContainsKey(neighborIdx))
                    {
                        _cameFrom.Add(neighborIdx, currentIdx);
                        _queue.Enqueue(neighborIdx);
                    }
                }
            }

            LastNodesExpanded = nodesExpanded;
            return false;
        }

        // ===== PATH RECONSTRUCTION =====

        private void ReconstructPath(int startIdx, int goalIdx, SharedGrid grid,
            ref NativeList<GridCoord> path)
        {
            path.Clear();
            int current = goalIdx;
            int safety = 0;

            while (current != -1 && safety < 10000)
            {
                safety++;
                path.Add(grid.FromFlatIndex(current));
                current = _cameFrom[current];
            }

            // Reverse in-place
            int left = 0;
            int right = path.Length - 1;
            while (left < right)
            {
                GridCoord temp = path[left];
                path[left] = path[right];
                path[right] = temp;
                left++;
                right--;
            }
        }
    }
}
