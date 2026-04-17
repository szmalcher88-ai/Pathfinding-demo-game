// AStarJob.cs - Phase 1: Pathfinding Foundation
// Burst-compiled A* job for bulk agent pathfinding on multi-layer grid

using System.Runtime.CompilerServices;
using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;

namespace NeuralArchitects
{
    /// <summary>
    /// Burst-compiled A* job for parallel pathfinding on a grid snapshot.
    /// Processes a single path request per job instance. Schedule multiple for bulk processing.
    /// </summary>
    [BurstCompile]
    public struct AStarJob : IJob
    {
        // ===== INPUT =====

        [ReadOnly] public NativeArray<byte> GridData;
        public int GridWidth;
        public int GridHeight;
        public int GridLayers;
        public int CellsPerLayer;

        public int StartX;
        public int StartY;
        public int StartLayer;
        public int GoalX;
        public int GoalY;
        public int GoalLayer;

        public int MaxNodes;
        public float HeuristicWeight;
        public float LayerTransitionPenalty;

        // ===== OUTPUT =====

        /// <summary>
        /// Path result coordinates written sequentially. Pre-allocate with max expected path length.
        /// </summary>
        [WriteOnly] public NativeArray<int> PathX;
        [WriteOnly] public NativeArray<int> PathY;
        [WriteOnly] public NativeArray<int> PathLayer;

        /// <summary>
        /// PathLength[0] = number of path nodes (0 if no path).
        /// NodesExpanded[0] = number of nodes expanded.
        /// </summary>
        public NativeArray<int> PathLength;
        public NativeArray<int> NodesExpanded;

        // ===== EXECUTION =====

        public void Execute()
        {
            int startIdx = ToFlatIndex(StartX, StartY, StartLayer);
            int goalIdx = ToFlatIndex(GoalX, GoalY, GoalLayer);

            // Validate start and goal
            if (!IsWalkable(StartX, StartY, StartLayer) || !IsWalkable(GoalX, GoalY, GoalLayer))
            {
                PathLength[0] = 0;
                NodesExpanded[0] = 0;
                return;
            }

            // Trivial case
            if (startIdx == goalIdx)
            {
                PathX[0] = StartX;
                PathY[0] = StartY;
                PathLayer[0] = StartLayer;
                PathLength[0] = 1;
                NodesExpanded[0] = 0;
                return;
            }

            // Allocate working containers
            var gCosts = new NativeHashMap<int, float>(MaxNodes, Allocator.Temp);
            var parents = new NativeHashMap<int, int>(MaxNodes, Allocator.Temp);
            var closedSet = new NativeHashSet<int>(MaxNodes, Allocator.Temp);
            var openHeap = new NativeList<HeapEntry>(MaxNodes, Allocator.Temp);

            float h = Heuristic(StartX, StartY, StartLayer, GoalX, GoalY, GoalLayer);

            gCosts.Add(startIdx, 0f);
            parents.Add(startIdx, -1);
            HeapPush(ref openHeap, startIdx, h * HeuristicWeight);

            int nodesExpanded = 0;

            // Neighbor offsets: 4 cardinal + 2 vertical
            var neighborCoords = new NativeList<int>(6, Allocator.Temp); // stores flat indices
            var neighborXs = new NativeList<int>(6, Allocator.Temp);
            var neighborYs = new NativeList<int>(6, Allocator.Temp);
            var neighborLayers = new NativeList<int>(6, Allocator.Temp);

            while (openHeap.Length > 0 && nodesExpanded < MaxNodes)
            {
                HeapEntry current = HeapPop(ref openHeap);
                int currentIdx = current.FlatIndex;

                if (currentIdx == goalIdx)
                {
                    // Reconstruct path
                    int pathLen = ReconstructPath(startIdx, goalIdx, ref parents);
                    PathLength[0] = pathLen;
                    NodesExpanded[0] = nodesExpanded;

                    gCosts.Dispose();
                    parents.Dispose();
                    closedSet.Dispose();
                    openHeap.Dispose();
                    neighborCoords.Dispose();
                    neighborXs.Dispose();
                    neighborYs.Dispose();
                    neighborLayers.Dispose();
                    return;
                }

                if (closedSet.Contains(currentIdx))
                    continue;

                closedSet.Add(currentIdx);
                nodesExpanded++;

                // Decode current position
                int curLayer = currentIdx / CellsPerLayer;
                int remainder = currentIdx - curLayer * CellsPerLayer;
                int curY = remainder / GridWidth;
                int curX = remainder - curY * GridWidth;

                float currentG = gCosts[currentIdx];

                // Get neighbors
                GetNeighbors(curX, curY, curLayer,
                    ref neighborCoords, ref neighborXs, ref neighborYs, ref neighborLayers);

                for (int i = 0; i < neighborCoords.Length; i++)
                {
                    int nIdx = neighborCoords[i];

                    if (closedSet.Contains(nIdx))
                        continue;

                    int nx = neighborXs[i];
                    int ny = neighborYs[i];
                    int nl = neighborLayers[i];

                    float moveCost = (nl != curLayer) ? LayerTransitionPenalty : 1.0f;
                    float tentativeG = currentG + moveCost;

                    bool isNew = !gCosts.ContainsKey(nIdx);

                    if (isNew || tentativeG < gCosts[nIdx])
                    {
                        if (isNew)
                        {
                            gCosts.Add(nIdx, tentativeG);
                            parents.Add(nIdx, currentIdx);
                        }
                        else
                        {
                            gCosts[nIdx] = tentativeG;
                            parents[nIdx] = currentIdx;
                        }

                        float nH = Heuristic(nx, ny, nl, GoalX, GoalY, GoalLayer);
                        float nF = tentativeG + nH * HeuristicWeight;
                        HeapPush(ref openHeap, nIdx, nF);
                    }
                }
            }

            PathLength[0] = 0;
            NodesExpanded[0] = nodesExpanded;

            gCosts.Dispose();
            parents.Dispose();
            closedSet.Dispose();
            openHeap.Dispose();
            neighborCoords.Dispose();
            neighborXs.Dispose();
            neighborYs.Dispose();
            neighborLayers.Dispose();
        }

        // ===== HELPERS =====

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private int ToFlatIndex(int x, int y, int layer)
        {
            return x + y * GridWidth + layer * CellsPerLayer;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private bool IsWalkable(int x, int y, int layer)
        {
            if (x < 0 || x >= GridWidth || y < 0 || y >= GridHeight ||
                layer < 0 || layer >= GridLayers)
                return false;

            byte cell = GridData[x + y * GridWidth + layer * CellsPerLayer];
            return (cell & (byte)CellState.Walkable) != 0 &&
                   (cell & (byte)CellState.Blocked) == 0;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private float Heuristic(int ax, int ay, int al, int bx, int by, int bl)
        {
            int dx = ax > bx ? ax - bx : bx - ax;
            int dy = ay > by ? ay - by : by - ay;
            int dl = al > bl ? al - bl : bl - al;
            return dx + dy + dl * LayerTransitionPenalty;
        }

        private void GetNeighbors(int x, int y, int layer,
            ref NativeList<int> coords, ref NativeList<int> xs,
            ref NativeList<int> ys, ref NativeList<int> layers)
        {
            coords.Clear();
            xs.Clear();
            ys.Clear();
            layers.Clear();

            // 4 cardinal neighbors
            if (x > 0 && IsWalkable(x - 1, y, layer))
            {
                coords.Add(ToFlatIndex(x - 1, y, layer));
                xs.Add(x - 1); ys.Add(y); layers.Add(layer);
            }
            if (x < GridWidth - 1 && IsWalkable(x + 1, y, layer))
            {
                coords.Add(ToFlatIndex(x + 1, y, layer));
                xs.Add(x + 1); ys.Add(y); layers.Add(layer);
            }
            if (y > 0 && IsWalkable(x, y - 1, layer))
            {
                coords.Add(ToFlatIndex(x, y - 1, layer));
                xs.Add(x); ys.Add(y - 1); layers.Add(layer);
            }
            if (y < GridHeight - 1 && IsWalkable(x, y + 1, layer))
            {
                coords.Add(ToFlatIndex(x, y + 1, layer));
                xs.Add(x); ys.Add(y + 1); layers.Add(layer);
            }

            // Ramp UP: current cell is ramp -> connect above
            if (layer < GridLayers - 1)
            {
                int curIdx = x + y * GridWidth + layer * CellsPerLayer;
                if ((GridData[curIdx] & (byte)CellState.Ramp) != 0)
                {
                    if (IsWalkable(x, y, layer + 1))
                    {
                        coords.Add(ToFlatIndex(x, y, layer + 1));
                        xs.Add(x); ys.Add(y); layers.Add(layer + 1);
                    }
                }
            }

            // Ramp DOWN: cell below is ramp -> connect below
            if (layer > 0)
            {
                int belowIdx = x + y * GridWidth + (layer - 1) * CellsPerLayer;
                if ((GridData[belowIdx] & (byte)CellState.Ramp) != 0)
                {
                    if (IsWalkable(x, y, layer - 1))
                    {
                        coords.Add(ToFlatIndex(x, y, layer - 1));
                        xs.Add(x); ys.Add(y); layers.Add(layer - 1);
                    }
                }
            }
        }

        private int ReconstructPath(int startIdx, int goalIdx, ref NativeHashMap<int, int> parentMap)
        {
            // First pass: count path length
            int length = 0;
            int current = goalIdx;
            while (current != startIdx && length < 10000)
            {
                length++;
                current = parentMap[current];
            }
            length++; // Include start

            // Cap to output array size
            int maxLen = PathX.Length;
            if (length > maxLen) length = maxLen;

            // Second pass: write path in reverse order, then we already have indices
            current = goalIdx;
            int writeIdx = length - 1;
            int safety = 0;
            while (current != startIdx && writeIdx > 0 && safety < 10000)
            {
                safety++;
                int layer = current / CellsPerLayer;
                int rem = current - layer * CellsPerLayer;
                int y = rem / GridWidth;
                int x = rem - y * GridWidth;

                PathX[writeIdx] = x;
                PathY[writeIdx] = y;
                PathLayer[writeIdx] = layer;
                writeIdx--;

                current = parentMap[current];
            }

            // Write start
            PathX[0] = StartX;
            PathY[0] = StartY;
            PathLayer[0] = StartLayer;

            return length;
        }

        // ===== INLINE HEAP =====

        private struct HeapEntry
        {
            public int FlatIndex;
            public float F;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static void HeapPush(ref NativeList<HeapEntry> heap, int flatIndex, float f)
        {
            heap.Add(new HeapEntry { FlatIndex = flatIndex, F = f });
            int index = heap.Length - 1;
            while (index > 0)
            {
                int parentIdx = (index - 1) / 2;
                if (heap[index].F >= heap[parentIdx].F) break;
                HeapEntry temp = heap[index];
                heap[index] = heap[parentIdx];
                heap[parentIdx] = temp;
                index = parentIdx;
            }
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static HeapEntry HeapPop(ref NativeList<HeapEntry> heap)
        {
            HeapEntry min = heap[0];
            int lastIdx = heap.Length - 1;
            heap[0] = heap[lastIdx];
            heap.RemoveAt(lastIdx);

            if (heap.Length > 0)
            {
                int index = 0;
                int count = heap.Length;
                while (true)
                {
                    int smallest = index;
                    int left = 2 * index + 1;
                    int right = 2 * index + 2;

                    if (left < count && heap[left].F < heap[smallest].F)
                        smallest = left;
                    if (right < count && heap[right].F < heap[smallest].F)
                        smallest = right;
                    if (smallest == index) break;

                    HeapEntry temp = heap[index];
                    heap[index] = heap[smallest];
                    heap[smallest] = temp;
                    index = smallest;
                }
            }

            return min;
        }
    }
}
