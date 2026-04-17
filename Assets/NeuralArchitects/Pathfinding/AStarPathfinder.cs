// AStarPathfinder.cs - Phase 1: Pathfinding Foundation
// A* adapted from framework for multi-layer grid with min-heap priority queue

using System.Runtime.CompilerServices;
using Unity.Collections;

namespace NeuralArchitects
{
    /// <summary>
    /// A* pathfinding for multi-layer grids with layer-aware heuristic.
    /// Adapted from framework AStarPathfinder with GridCoord support.
    /// </summary>
    public class AStarPathfinder : IPathfinder
    {
        // ===== INTERFACE =====

        public string Name { get { return "A*"; } }
        public int LastNodesExpanded { get; private set; }

        // ===== INTERNAL STATE =====

        private const int MAX_NEIGHBORS = 6; // 4 cardinal + 2 ramp (up/down)

        private struct AStarNode
        {
            public int FlatIndex;
            public int ParentFlatIndex;
            public float G;
            public float H;
            public float F;
        }

        // Pre-allocated containers (reused across calls)
        private NativeHashMap<int, AStarNode> _nodeInfo;
        private NativeHashSet<int> _closedSet;
        private NativeList<GridCoord> _neighbors;
        private NativeList<HeapEntry> _openHeap;
        private bool _allocated;
        private int _capacity;

        private struct HeapEntry
        {
            public int FlatIndex;
            public float F;
        }

        // ===== LIFECYCLE =====

        /// <summary>
        /// Create an A* pathfinder with pre-allocated containers.
        /// </summary>
        public AStarPathfinder(int initialCapacity = 4096)
        {
            _capacity = initialCapacity;
            AllocateContainers();
        }

        private void AllocateContainers()
        {
            if (_allocated) DisposeContainers();

            _nodeInfo = new NativeHashMap<int, AStarNode>(_capacity, Allocator.Persistent);
            _closedSet = new NativeHashSet<int>(_capacity, Allocator.Persistent);
            _neighbors = new NativeList<GridCoord>(MAX_NEIGHBORS, Allocator.Persistent);
            _openHeap = new NativeList<HeapEntry>(_capacity, Allocator.Persistent);
            _allocated = true;
        }

        private void DisposeContainers()
        {
            if (!_allocated) return;
            if (_nodeInfo.IsCreated) _nodeInfo.Dispose();
            if (_closedSet.IsCreated) _closedSet.Dispose();
            if (_neighbors.IsCreated) _neighbors.Dispose();
            if (_openHeap.IsCreated) _openHeap.Dispose();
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
            _nodeInfo.Clear();
            _closedSet.Clear();
            _neighbors.Clear();
            _openHeap.Clear();
            LastNodesExpanded = 0;
        }

        // ===== PATHFINDING =====

        public bool FindPath(GridCoord start, GridCoord goal, SharedGrid grid,
            ref NativeList<GridCoord> path, PathfindingConfig config)
        {
            Reset();
            path.Clear();

            // Validate start and goal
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

            float h = Heuristic(start, goal, config.LayerTransitionPenalty);

            AStarNode startNode = new AStarNode
            {
                FlatIndex = startIdx,
                ParentFlatIndex = -1,
                G = 0f,
                H = h * config.HeuristicWeight,
                F = h * config.HeuristicWeight
            };

            _nodeInfo.Add(startIdx, startNode);
            HeapPush(startIdx, startNode.F);

            int nodesExpanded = 0;

            while (_openHeap.Length > 0 && nodesExpanded < config.MaxNodes)
            {
                // Pop min from heap
                HeapEntry current = HeapPop();
                int currentIdx = current.FlatIndex;

                if (currentIdx == goalIdx)
                {
                    LastNodesExpanded = nodesExpanded;
                    ReconstructPath(startIdx, goalIdx, grid, ref path);
                    return true;
                }

                if (_closedSet.Contains(currentIdx))
                    continue;

                _closedSet.Add(currentIdx);
                nodesExpanded++;

                AStarNode currentNode = _nodeInfo[currentIdx];
                GridCoord currentCoord = grid.FromFlatIndex(currentIdx);

                // Get neighbors
                grid.GetNeighbors(currentCoord, ref _neighbors);

                for (int i = 0; i < _neighbors.Length; i++)
                {
                    GridCoord neighborCoord = _neighbors[i];
                    int neighborIdx = grid.ToFlatIndex(neighborCoord);

                    if (_closedSet.Contains(neighborIdx))
                        continue;

                    float moveCost = GetMoveCost(currentCoord, neighborCoord, config.LayerTransitionPenalty);
                    float tentativeG = currentNode.G + moveCost;

                    bool isNew = !_nodeInfo.ContainsKey(neighborIdx);

                    if (isNew || tentativeG < _nodeInfo[neighborIdx].G)
                    {
                        float nH = Heuristic(neighborCoord, goal, config.LayerTransitionPenalty)
                                   * config.HeuristicWeight;
                        float nF = tentativeG + nH;

                        AStarNode neighborNode = new AStarNode
                        {
                            FlatIndex = neighborIdx,
                            ParentFlatIndex = currentIdx,
                            G = tentativeG,
                            H = nH,
                            F = nF
                        };

                        if (isNew)
                        {
                            _nodeInfo.Add(neighborIdx, neighborNode);
                        }
                        else
                        {
                            _nodeInfo[neighborIdx] = neighborNode;
                        }

                        HeapPush(neighborIdx, nF);
                    }
                }
            }

            LastNodesExpanded = nodesExpanded;
            return false; // No path found
        }

        // ===== HEURISTIC =====

        /// <summary>
        /// Multi-layer heuristic: Manhattan XY + layer distance * penalty.
        /// Admissible when LayerTransitionPenalty >= actual ramp cost.
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static float Heuristic(GridCoord a, GridCoord b, float layerPenalty)
        {
            int dx = a.X > b.X ? a.X - b.X : b.X - a.X;
            int dy = a.Y > b.Y ? a.Y - b.Y : b.Y - a.Y;
            int dl = a.Layer > b.Layer ? a.Layer - b.Layer : b.Layer - a.Layer;
            return dx + dy + dl * layerPenalty;
        }

        /// <summary>
        /// Movement cost: 1.0 for same-layer cardinal, layerPenalty for layer transition.
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static float GetMoveCost(GridCoord from, GridCoord to, float layerPenalty)
        {
            if (from.Layer != to.Layer)
                return layerPenalty;
            return 1.0f;
        }

        // ===== PATH RECONSTRUCTION =====

        private void ReconstructPath(int startIdx, int goalIdx, SharedGrid grid,
            ref NativeList<GridCoord> path)
        {
            // Count path length first
            int length = 0;
            int current = goalIdx;
            while (current != startIdx && length < 10000)
            {
                length++;
                current = _nodeInfo[current].ParentFlatIndex;
            }
            length++; // Include start

            // Build path in reverse, then reverse
            path.Clear();
            current = goalIdx;
            int safety = 0;
            while (current != startIdx && safety < 10000)
            {
                safety++;
                path.Add(grid.FromFlatIndex(current));
                current = _nodeInfo[current].ParentFlatIndex;
            }
            path.Add(grid.FromFlatIndex(startIdx));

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

        // ===== MIN-HEAP (INLINE) =====

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private void HeapPush(int flatIndex, float f)
        {
            _openHeap.Add(new HeapEntry { FlatIndex = flatIndex, F = f });
            HeapifyUp(_openHeap.Length - 1);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private HeapEntry HeapPop()
        {
            HeapEntry min = _openHeap[0];
            int lastIdx = _openHeap.Length - 1;
            _openHeap[0] = _openHeap[lastIdx];
            _openHeap.RemoveAt(lastIdx);

            if (_openHeap.Length > 0)
                HeapifyDown(0);

            return min;
        }

        private void HeapifyUp(int index)
        {
            while (index > 0)
            {
                int parentIdx = (index - 1) / 2;
                if (_openHeap[index].F >= _openHeap[parentIdx].F) break;

                HeapEntry temp = _openHeap[index];
                _openHeap[index] = _openHeap[parentIdx];
                _openHeap[parentIdx] = temp;
                index = parentIdx;
            }
        }

        private void HeapifyDown(int index)
        {
            int count = _openHeap.Length;
            while (true)
            {
                int smallest = index;
                int left = 2 * index + 1;
                int right = 2 * index + 2;

                if (left < count && _openHeap[left].F < _openHeap[smallest].F)
                    smallest = left;

                if (right < count && _openHeap[right].F < _openHeap[smallest].F)
                    smallest = right;

                if (smallest == index) break;

                HeapEntry temp = _openHeap[index];
                _openHeap[index] = _openHeap[smallest];
                _openHeap[smallest] = temp;
                index = smallest;
            }
        }
    }
}
