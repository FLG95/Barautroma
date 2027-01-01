using UnityEngine;

public class WaterGap : MonoBehaviour
{
    public enum GapType
    {
        HorizontalDoor,
        VerticalHatch
    }

    [Header("Type et salles reliées")] public GapType gapType = GapType.HorizontalDoor;
    public SubmarineRoomWater roomA; // Pour VerticalHatch : la salle du HAUT
    public SubmarineRoomWater roomB; // Pour VerticalHatch : la salle du BAS

    [Header("Ouverture")] [Range(0f, 1f)] public float openRatio = 0f;
    public float flowSpeed = 12f;
    public float doorTopOffset = 0.05f; // Ajuste finement si l'eau est un poil trop basse/haute sous le cadre
    public SubmarineHull linkedHull; // Optionnel : si assigné, pilote openRatio automatiquement
    public int widthInCells = 0; // 0 = auto (1 pour une brèche, 2 pour une porte)

    [Header("Visuel de vagues (optionnel, rempli par le Builder)")]
    public SubmarineWaterGrid visualGridA;

    public SubmarineWaterGrid visualGridB;

    private SubmarineWaterGrid GridA => visualGridA != null ? visualGridA : (roomA != null ? roomA.Grid : null);
    private SubmarineWaterGrid GridB => visualGridB != null ? visualGridB : (roomB != null ? roomB.Grid : null);

    private BoxCollider _col;
    private bool _wasOpen = false;
    
    private void Start()
    {
        if (roomA != null && !roomA.connectedGaps.Contains(this))
            roomA.connectedGaps.Add(this);
        if (roomB != null && !roomB.connectedGaps.Contains(this))
            roomB.connectedGaps.Add(this);

        if (linkedHull == null)
            TryGetComponent(out linkedHull);

        TryGetComponent(out _col);
    }

    private void FixedUpdate()
    {
        if (linkedHull != null)
            openRatio = linkedHull.IsPassable ? 1f : 0f;

        
        if (openRatio <= 0.001f) return;
        
        bool justOpened = !_wasOpen;
        _wasOpen = true;

        float dt = Time.fixedDeltaTime;

        bool hasA = GridA != null;
        bool hasB = GridB != null;

        // Cas 1 : Porte/brèche vers l'océan
        if (hasA != hasB)
        {
            SubmarineWaterGrid insideGrid = hasA ? GridA : GridB;
            SubmarineRoomWater insideRoom = hasA ? roomA : roomB;
            Vector3 doorPos = transform.position;
            Vector3 dirInto = insideRoom.transform.position - doorPos;
            dirInto.y = 0f;
            dirInto = dirInto.sqrMagnitude > 0.001f ? dirInto.normalized : transform.forward;
            Vector3 side = Vector3.Cross(Vector3.up, dirInto).normalized;

            float halfCell = insideGrid.cellSize * 0.5f;
            float inset = Mathf.Max(0.6f * insideGrid.cellSize, 0.35f);
            float[] offsets = linkedHull != null ? new[] { 0f } : new[] { -halfCell, halfCell };

            float doorMinY = GetOpeningMinWorldY();
            float doorMaxY = GetDoorMaxWorldY();

            foreach (float offset in offsets)
            {
                Vector3 samplePos = doorPos + dirInto * inset + side * offset;

                // À l'instant exact où le mur casse : remplit immédiatement la cellule à hauteur de la brèche
                // pour éviter tout creux brutal d'aspiration dans la salle.
                if (justOpened)
                    insideGrid.FillColumnUpToWorldY(samplePos, doorMaxY);

                SubmarineWaterGrid.TransferFromOcean(
                    insideGrid,
                    samplePos,
                    flowSpeed * openRatio,
                    doorMinY,
                    doorMaxY,
                    dt
                );
            }

            return;
        }

        if (!hasA || !hasB) return;

        // Cas 2 : Entre deux salles internes
        if (gapType == GapType.HorizontalDoor)
        {
            Vector3 doorPos = transform.position;
            Vector3 dirToA = roomA.transform.position - doorPos;
            dirToA.y = 0f;
            dirToA = dirToA.sqrMagnitude > 0.001f ? dirToA.normalized : transform.forward;
            Vector3 side = Vector3.Cross(Vector3.up, dirToA).normalized;

            float halfCell = GridA.cellSize * 0.5f;
            float inset = Mathf.Max(0.6f * GridA.cellSize, 0.35f);
            float[] offsets = linkedHull != null
                ? new[] { 0f }
                : new[] { -halfCell, halfCell };

            float doorMinY = GetOpeningMinWorldY();
            float doorMaxY = GetDoorMaxWorldY();

            foreach (float offset in offsets)
            {
                Vector3 lateral = side * offset;
                SubmarineWaterGrid.TransferBetweenCells(
                    GridA, doorPos + dirToA * inset + lateral,
                    GridB, doorPos - dirToA * inset + lateral,
                    flowSpeed * openRatio,
                    doorMinY,
                    doorMaxY,
                    dt
                );
            }
        }
        else // VerticalHatch (roomA = haut, roomB = bas)
        {
            SubmarineWaterGrid.TransferVerticalBetweenCells(
                GridA, // salle du haut
                GridB, // salle du bas
                transform.position,
                flowSpeed * openRatio,
                dt
            );
        }
    }

    private void LateUpdate()
    {
        if (openRatio <= 0.05f || gapType != GapType.HorizontalDoor) return;

        bool hasA = GridA != null;
        bool hasB = GridB != null;
        if (!hasA && !hasB) return;

        Vector3 doorPos = transform.position;
        float doorMinY = GetOpeningMinWorldY();
        float doorMaxY = GetDoorMaxWorldY();

        // Cas Océan
        if (hasA != hasB)
        {
            SubmarineWaterGrid insideGrid = hasA ? GridA : GridB;
            SubmarineRoomWater insideRoom = hasA ? roomA : roomB;
            Vector3 dirInto = insideRoom.transform.position - doorPos;
            dirInto.y = 0f;
            dirInto = dirInto.sqrMagnitude > 0.001f ? dirInto.normalized : transform.forward;
            Vector3 side = Vector3.Cross(Vector3.up, dirInto).normalized;

            float vCell = insideGrid.cellSize / insideGrid.visualSubdivision;
            float halfWidth = GetEffectiveHalfWidth(insideGrid);
            int steps = Mathf.Max(0, Mathf.FloorToInt(halfWidth / vCell));
            int blendCells = insideGrid.visualSubdivision;

            // Facteur en cloche le long de la largeur de la brèche (1 au centre, plus doux sur les bords)
            for (int k = -steps; k <= steps; k++)
            {
                Vector3 p = doorPos + side * (k * vCell);
                float edgeT = steps > 0 ? Mathf.Abs(k) / (float)steps : 0f;
                float lateralWeight = 1f - (edgeT * edgeT); // 1 au centre, décroît en douceur vers les bords

                SubmarineWaterGrid.WeldBoundaryToOcean(insideGrid, p, dirInto, doorMaxY, blendCells, lateralWeight);
            }

            insideGrid.RebuildMesh();
            return;
        }

        // Cas 2 salles internes
        Vector3 dirToA = roomA.transform.position - doorPos;
        dirToA.y = 0f;
        dirToA = dirToA.sqrMagnitude > 0.001f ? dirToA.normalized : transform.forward;
        Vector3 sideInternal = Vector3.Cross(Vector3.up, dirToA).normalized;

        float vCellInternal = GridA.cellSize / GridA.visualSubdivision;
        float halfWidthInternal = GetEffectiveHalfWidth(GridA);
        int stepsInternal = Mathf.Max(0, Mathf.FloorToInt(halfWidthInternal / vCellInternal));
        int blendCellsInternal = GridA.visualSubdivision;

        for (int k = -stepsInternal; k <= stepsInternal; k++)
        {
            Vector3 p = doorPos + sideInternal * (k * vCellInternal);
            SubmarineWaterGrid.WeldBoundaryVertices(
                GridA, p, dirToA,
                GridB, p, -dirToA,
                doorMinY, doorMaxY,
                blendCellsInternal
            );
        }

        GridA.RebuildMesh();
        GridB.RebuildMesh();
    }

    private float GetEffectiveHalfWidth(SubmarineWaterGrid refGrid)
    {
        if (widthInCells > 0)
            return widthInCells * refGrid.cellSize * 0.5f;

        // Auto : 1 case physique pour une brèche (linkedHull != null), 2 cases pour une porte
        int cells = linkedHull != null ? 1 : 2;
        return cells * refGrid.cellSize * 0.5f;
    }

    private float GetOpeningMinWorldY()
    {
        if (_col != null)
            return _col.bounds.min.y;
        return transform.position.y - 1.0f;
    }

    private float GetDoorMaxWorldY()
    {
        if (_col != null)
            return _col.bounds.max.y + doorTopOffset;
        return transform.position.y + 1.0f + doorTopOffset;
    }
}