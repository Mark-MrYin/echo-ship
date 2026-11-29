using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

public sealed partial class EchoPrototype
{
    private const int DeckWidth = 67, DeckDepth = 37, CollisionTileSize = 2;
    private const int CollisionColumns = (DeckWidth + CollisionTileSize - 1) / CollisionTileSize;
    private const int CollisionRows = (DeckDepth + CollisionTileSize - 1) / CollisionTileSize;
    private const float CollisionPadding = HunterBodyOffset + HunterBodyRadius;
    private readonly List<Rect>[] floorTiles = new List<Rect>[CollisionColumns * CollisionRows];
    private readonly List<Rect>[] solidTiles = new List<Rect>[CollisionColumns * CollisionRows];
    private static readonly Vector2Int[] Directions = { Vector2Int.right, Vector2Int.left, Vector2Int.up, Vector2Int.down };
    private Door[] navigationDoors;
    private NavigationGrid crewGrid, hunterGrid;
    private int[] pathCost, pathParent;
    private Queue<int>[] pathFrontier;
    private readonly Stack<Vector2> pathScratch = new Stack<Vector2>();

    private sealed class NavigationGrid
    {
        public readonly int Scale, Columns, Rows;
        public readonly byte[] Axes;
        public readonly int[] DoorMasks;

        public NavigationGrid(int scale)
        {
            Scale = scale;
            Columns = DeckWidth * scale;
            Rows = DeckDepth * scale;
            Axes = new byte[Columns * Rows];
            DoorMasks = new int[Axes.Length];
        }
    }

    private static void IndexCollisionRects(List<Rect> rectangles, List<Rect>[] tiles, float padding)
    {
        foreach (Rect rectangle in rectangles)
        {
            int left = Mathf.Clamp(Mathf.FloorToInt((rectangle.xMin - padding) / CollisionTileSize), 0, CollisionColumns - 1);
            int right = Mathf.Clamp(Mathf.FloorToInt((rectangle.xMax + padding) / CollisionTileSize), 0, CollisionColumns - 1);
            int top = Mathf.Clamp(Mathf.FloorToInt((rectangle.yMin - padding) / CollisionTileSize), 0, CollisionRows - 1);
            int bottom = Mathf.Clamp(Mathf.FloorToInt((rectangle.yMax + padding) / CollisionTileSize), 0, CollisionRows - 1);
            for (int z = top; z <= bottom; z++)
                for (int x = left; x <= right; x++)
                    (tiles[x + z * CollisionColumns] ??= new List<Rect>()).Add(rectangle);
        }
    }

    private bool CanStand(Vector2 point, float radius, bool ignoreDoors = false)
    {
        int x = Mathf.FloorToInt(point.x / CollisionTileSize);
        int z = Mathf.FloorToInt(point.y / CollisionTileSize);
        if (x < 0 || z < 0 || x >= CollisionColumns || z >= CollisionRows) return false;
        int tile = x + z * CollisionColumns;
        List<Rect> localFloors = floorTiles[tile];
        if (localFloors == null) return false;
        bool hasFloor = false;
        foreach (Rect floor in localFloors)
        {
            if (!floor.Contains(point)) continue;
            hasFloor = true;
            break;
        }
        if (!hasFloor) return false;
        List<Rect> localSolids = radius <= CollisionPadding ? solidTiles[tile] : solid;
        if (localSolids != null)
            foreach (Rect obstacle in localSolids)
                if (Inside(obstacle, point, radius)) return false;
        if (!ignoreDoors)
            foreach (Door door in navigationDoors)
                if (!NavigationDoorOpen(door) && DoorContains(door, point, radius)) return false;
        return true;
    }

    private static bool NavigationDoorOpen(Door door) => door.Open && door.Progress >= .74f;

    private int ClosedNavigationDoors()
    {
        int mask = 0;
        for (int i = 0; i < navigationDoors.Length; i++)
            if (!NavigationDoorOpen(navigationDoors[i])) mask |= 1 << i;
        return mask;
    }

    private void BakeWalkability()
    {
        IndexCollisionRects(floors, floorTiles, 0);
        IndexCollisionRects(solid, solidTiles, CollisionPadding);
        navigationDoors = doors.Values.ToArray();
        crewGrid = BakeNavigationGrid(2, PlayerRadius);
        hunterGrid = BakeNavigationGrid(HunterGridScale, HunterRadius);
        int states = hunterGrid.Axes.Length * 2;
        pathCost = new int[states];
        pathParent = new int[states];
        pathFrontier = new Queue<int>[states * 2 + hunterGrid.Columns + hunterGrid.Rows];
    }

    private NavigationGrid BakeNavigationGrid(int scale, float radius)
    {
        bool hunter = radius == HunterRadius;
        var grid = new NavigationGrid(scale);
        for (int z = 0; z < grid.Rows; z++)
            for (int x = 0; x < grid.Columns; x++)
            {
                var point = new Vector2(x, z) / scale;
                if (!CanStand(point, hunter ? HunterNavRadius : radius, true)) continue;
                int cell = x + z * grid.Columns;
                if (!hunter || HunterFits(point, Vector2.right, true)) grid.Axes[cell] |= 1;
                if (!hunter || HunterFits(point, Vector2.up, true)) grid.Axes[cell] |= 2;
                if (hunter && grid.Axes[cell] == 3 && HunterTurnClear(point, Vector2.right, 180, true))
                    grid.Axes[cell] |= 4;
                for (int i = 0; i < navigationDoors.Length; i++)
                    if (DoorContains(navigationDoors[i], point, radius)) grid.DoorMasks[cell] |= 1 << i;
            }
        return grid;
    }

    // Callers consume this scratch path immediately, or copy it to the hunter's active route.
    private (Stack<Vector2> Points, bool HasEntry) FindPath(Vector2 a, Vector2 b, float radius = PlayerRadius, int budget = 1800,
        Vector2 facing = default)
    {
        bool hunter = radius == HunterRadius;
        NavigationGrid grid = hunter ? hunterGrid : crewGrid;
        int columns = grid.Columns, scale = grid.Scale;
        int axesPerCell = hunter ? 2 : 1;
        Vector2Int start = Vector2Int.RoundToInt(a * scale), goal = Vector2Int.RoundToInt(b * scale);
        start.Clamp(Vector2Int.zero, new Vector2Int(columns - 1, grid.Rows - 1));
        goal.Clamp(Vector2Int.zero, new Vector2Int(columns - 1, grid.Rows - 1));
        int closest = -1, closestDistance = int.MaxValue;
        int closedDoors = ClosedNavigationDoors();
        Array.Fill(pathCost, int.MaxValue, 0, grid.Axes.Length * axesPerCell);
        int first = pathFrontier.Length, highest = 0;

        void Seed(int x, int z, int axis, int cost)
        {
            int state = (x + z * columns) * axesPerCell + axis;
            int priority = cost + Mathf.Abs(x - goal.x) + Mathf.Abs(z - goal.y);
            pathCost[state] = cost;
            pathParent[state] = -1;
            (pathFrontier[priority] ??= new Queue<int>()).Enqueue(state);
            first = Mathf.Min(first, priority);
            highest = Mathf.Max(highest, priority);
        }

        if (hunter)
        {
            if (facing == Vector2.zero) facing = HunterFits(a, Vector2.right) ? Vector2.right : Vector2.up;
            // The actual position can be inside the grid's clearance margin near a wall or rack.
            for (int z = Mathf.Max(0, start.y - 2); z <= Mathf.Min(grid.Rows - 1, start.y + 2); z++)
                for (int x = Mathf.Max(0, start.x - 2); x <= Mathf.Min(columns - 1, start.x + 2); x++)
                {
                    int cell = x + z * columns;
                    if (grid.Axes[cell] == 0 || (grid.DoorMasks[cell] & closedDoors) != 0) continue;
                    var point = new Vector2(x, z) / scale;
                    Vector2 offset = point - a;
                    Vector2 entryFacing = facing;
                    if (offset.sqrMagnitude > .000001f &&
                        (!TryHunterHeading(a, facing, offset, out entryFacing) || !HunterRouteClear(a, point)))
                        continue;
                    int cost = Mathf.CeilToInt((Mathf.Abs(offset.x) + Mathf.Abs(offset.y)) * scale);
                    for (int axis = 0; axis < 2; axis++)
                    {
                        if ((grid.Axes[cell] & (1 << axis)) == 0) continue;
                        Vector2 heading = axis == 0 ? Vector2.right : Vector2.up;
                        if (TryHunterHeading(point, entryFacing, heading, out _)) Seed(x, z, axis, cost);
                    }
                }
        }
        else Seed(start.x, start.y, 0, 0);

        int lowest = first;
        while (budget > 0 && lowest <= highest)
        {
            Queue<int> queue = pathFrontier[lowest];
            if (queue == null || queue.Count == 0) { lowest++; continue; }
            int state = queue.Dequeue(), here = state / axesPerCell;
            int x = here % columns, z = here / columns;
            int dx = x - goal.x, dz = z - goal.y;
            // A better route can leave an older entry in the priority buckets.
            if (lowest != pathCost[state] + Mathf.Abs(dx) + Mathf.Abs(dz)) continue;
            int distance = dx * dx + dz * dz;
            if (distance < closestDistance) { closest = state; closestDistance = distance; }
            if (distance == 0) break;
            budget--;
            foreach (Vector2Int dir in Directions)
            {
                int nx = x + dir.x, nz = z + dir.y;
                if (nx < 0 || nz < 0 || nx >= columns || nz >= grid.Rows) continue;
                int next = nx + nz * columns, axis = dir.x != 0 ? 0 : 1;
                if ((grid.Axes[next] & (1 << axis)) == 0 || (grid.DoorMasks[next] & closedDoors) != 0) continue;
                bool turning = hunter && axis != state % 2;
                if (turning && (grid.Axes[here] & 4) == 0) continue;
                int nextState = next * axesPerCell + (hunter ? axis : 0);
                int steps = pathCost[state] + (turning ? 2 : 1);
                if (pathCost[nextState] <= steps) continue;
                pathCost[nextState] = steps;
                pathParent[nextState] = state;
                int priority = steps + Mathf.Abs(nx - goal.x) + Mathf.Abs(nz - goal.y);
                (pathFrontier[priority] ??= new Queue<int>()).Enqueue(nextState);
                highest = Mathf.Max(highest, priority);
            }
        }
        for (int i = first; i <= highest; i++) pathFrontier[i]?.Clear();
        pathScratch.Clear();
        int outgoingAxis = -1;
        for (int state = closest; state >= 0; state = pathParent[state])
        {
            int cell = state / axesPerCell;
            int axis = state % axesPerCell;
            bool seed = pathParent[state] < 0;
            if (hunter ? seed || axis != outgoingAxis : !seed)
                pathScratch.Push(new Vector2(cell % columns, cell / columns) / scale);
            outgoingAxis = axis;
        }
        return (pathScratch, closest >= 0);
    }
}
