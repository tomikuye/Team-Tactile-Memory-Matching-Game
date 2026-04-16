using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using TMPro;

public class TileLayoutManager : MonoBehaviour
{
    private const byte NO_NEIGHBOUR  = 255;
    private const byte EMPTY_TILE_ID = 0;

    private static readonly Vector2Int[] DirectionOffsets = new Vector2Int[]
    {
        new Vector2Int( 0,  1),   // NORTH (0)
        new Vector2Int(-1,  0),   // WEST  (1)
        new Vector2Int( 0, -1),   // SOUTH (2)
        new Vector2Int( 1,  0),   // EAST  (3)
    };

    private static readonly Vector2Int[] KeypadOffsets = new Vector2Int[]
    {
        new Vector2Int(-1,  1), new Vector2Int(0,  1), new Vector2Int(1,  1),
        new Vector2Int(-1,  0), new Vector2Int(0,  0), new Vector2Int(1,  0),
        new Vector2Int(-1, -1), new Vector2Int(0, -1), new Vector2Int(1, -1),
    };

    private static readonly int[] Remap0   = { 0,1,2,3,4,5,6,7,8 };
    private static readonly int[] Remap90  = { 6,3,0,7,4,1,8,5,2 };
    private static readonly int[] Remap180 = { 8,7,6,5,4,3,2,1,0 };
    private static readonly int[] Remap270 = { 2,5,8,1,4,7,0,3,6 };

    private Dictionary<byte, Vector2Int> tilePositions  = new Dictionary<byte, Vector2Int>();
    private Dictionary<byte, TileState>  knownTiles     = new Dictionary<byte, TileState>();
    private HashSet<byte>                placedTiles    = new HashSet<byte>();
    private Dictionary<byte, int>        tileRotations  = new Dictionary<byte, int>();
    private Dictionary<byte, int[]>      lbuttsKeyRemaps = new Dictionary<byte, int[]>();

    private Dictionary<int, (Vector2Int pos, int physicalId, int keyIndex, TileTopType tileTopType)> logicalPositions
        = new Dictionary<int, (Vector2Int, int, int, TileTopType)>();

    [SerializeField] private GameManager gameManager;
    [SerializeField] private TMP_Text    statusText;

    private bool discoveryComplete   = false;
    private bool calibrationComplete = false;

    private enum CalibrationState
    {
        WaitingForTopLeft,      // first gross press
        WaitingForTopRight,     // second gross press
        WaitingForLBUTTS        // per-tile keypad calibration
    }
    private CalibrationState calibState;

    private byte       topLeftTileId  = 0;
    private List<byte> lbuttsToCalibrate = new List<byte>();
    private int        lbuttsCalibIndex  = 0;

    private Dictionary<byte, bool> wasPressedLast = new Dictionary<byte, bool>();
    private bool wasLBUTTSPressed = false;

    private void OnEnable()  { UDPServer.OnTileSystemReceived += OnTileSystemReceived; }
    private void OnDisable() { UDPServer.OnTileSystemReceived -= OnTileSystemReceived; }

    private void OnTileSystemReceived(TileSystem system)
    {
        if (!discoveryComplete)
        {
            foreach (TileState state in system.Tiles)
            {
                if (state.MyId == EMPTY_TILE_ID) continue;
                knownTiles[state.MyId] = state;
            }
            discoveryComplete = true;
            BuildLayout();
            return;
        }

        if (!calibrationComplete)
            HandleCalibrationInput(system);
    }

    private void BuildLayout()
    {
        if (knownTiles.Count == 0)
        {
            Debug.LogWarning("[TileLayoutManager] No real tiles found.");
            return;
        }

        byte startId = GetFirstTileId();
        PlaceTile(startId, Vector2Int.zero);
        tileRotations[startId] = 0;

        Queue<byte> toProcess = new Queue<byte>();
        toProcess.Enqueue(startId);

        while (toProcess.Count > 0)
        {
            byte currentId = toProcess.Dequeue();
            if (!knownTiles.ContainsKey(currentId)) continue;

            TileState  current    = knownTiles[currentId];
            Vector2Int currentPos = tilePositions[currentId];
            int        currentRot = tileRotations[currentId];

            for (int localSlot = 0; localSlot < 4; localSlot++)
            {
                byte neighbourId = current.Neighbours[localSlot];
                if (neighbourId == NO_NEIGHBOUR)          continue;
                if (neighbourId == EMPTY_TILE_ID)         continue;
                if (!knownTiles.ContainsKey(neighbourId)) continue;
                if (placedTiles.Contains(neighbourId))    continue;

                int        worldSlot    = LocalToWorld(localSlot, currentRot);
                Vector2Int neighbourPos = currentPos + DirectionOffsets[worldSlot];

                TileState neighbour = knownTiles[neighbourId];
                bool      isAxisA   = (worldSlot == 0 || worldSlot == 2);
                int       backSlot  = FindBackSlot(neighbour, currentId, isAxisA);

                if (backSlot == -1)
                {
                    backSlot = FindBackSlot(neighbour, currentId, !isAxisA);
                    if (backSlot == -1)
                    {
                        Debug.LogWarning($"[TileLayoutManager] No back-link from {neighbourId} to {currentId}.");
                        continue;
                    }
                }

                int worldOpposite = (worldSlot + 2) % 4;
                int neighbourRot  = (worldOpposite - backSlot + 4) % 4;

                PlaceTile(neighbourId, neighbourPos);
                tileRotations[neighbourId] = neighbourRot;
                toProcess.Enqueue(neighbourId);

                Debug.Log($"[TileLayoutManager] Placed {neighbourId} at {neighbourPos} rot={neighbourRot * 90}°");
            }
        }

        // Init press tracking
        foreach (byte id in knownTiles.Keys)
            wasPressedLast[id] = false;

        // If only one tile, skip second gross press
        if (knownTiles.Count == 1)
        {
            calibState = CalibrationState.WaitingForTopLeft;
            SetStatus("Press any key on your tile to calibrate.");
        }
        else
        {
            calibState = CalibrationState.WaitingForTopLeft;
            SetStatus("Press any key on the tile in your top-left corner.");
        }
    }

    private void HandleCalibrationInput(TileSystem system)
    {
        if (calibState == CalibrationState.WaitingForTopLeft ||
            calibState == CalibrationState.WaitingForTopRight)
        {
            foreach (TileState state in system.Tiles)
            {
                if (state.MyId == EMPTY_TILE_ID) continue;
                if (!knownTiles.ContainsKey(state.MyId)) continue;

                bool isPressed = IsTilePressed(state);
                bool wasPressed = wasPressedLast.ContainsKey(state.MyId) && wasPressedLast[state.MyId];
                wasPressedLast[state.MyId] = isPressed;

                if (!isPressed || wasPressed) continue;

                if (calibState == CalibrationState.WaitingForTopLeft)
                {
                    topLeftTileId = state.MyId;
                    Debug.Log($"[TileLayoutManager] Top-left tile = {topLeftTileId} at {tilePositions[topLeftTileId]}");

                    if (knownTiles.Count == 1)
                    {
                        // Only one tile — no need for second press
                        ApplyGrossRotationFromTwoPoints(topLeftTileId, 255);
                        StartLBUTTSCalibrationOrFinish();
                    }
                    else
                    {
                        calibState = CalibrationState.WaitingForTopRight;
                        SetStatus("Now press any key on the tile to the RIGHT of it.");
                    }
                }
                else if (calibState == CalibrationState.WaitingForTopRight)
                {
                    if (state.MyId == topLeftTileId) continue; // same tile, ignore

                    byte topRightTileId = state.MyId;
                    Debug.Log($"[TileLayoutManager] Top-right tile = {topRightTileId} at {tilePositions[topRightTileId]}");

                    ApplyGrossRotationFromTwoPoints(topLeftTileId, topRightTileId);
                    StartLBUTTSCalibrationOrFinish();
                }

                return;
            }
        }
        else if (calibState == CalibrationState.WaitingForLBUTTS)
        {
            byte currentTileId = lbuttsToCalibrate[lbuttsCalibIndex];

            TileState state = null;
            foreach (TileState s in system.Tiles)
                if (s.MyId == currentTileId) { state = s; break; }

            if (state == null) return;

            bool anyPressed = IsAnyKeyPressed(state);
            if (!anyPressed) { wasLBUTTSPressed = false; return; }
            if (wasLBUTTSPressed) return;
            wasLBUTTSPressed = true;

            int pressedKey = -1;
            for (int k = 0; k < 9; k++)
                if (state.Tiletop.Value[k] == 1) { pressedKey = k; break; }

            if (pressedKey == -1) return;

            if (pressedKey != 0 && pressedKey != 2 && pressedKey != 6 && pressedKey != 8)
            {
                SetStatus($"Please press a corner key on the 3x3 tile ({lbuttsCalibIndex + 1}/{lbuttsToCalibrate.Count}).");
                wasLBUTTSPressed = false;
                return;
            }

            Debug.Log($"[TileLayoutManager] LBUTTS tile {currentTileId} top-left key = {pressedKey}");
            lbuttsKeyRemaps[currentTileId] = GetRemapForCorner(pressedKey);

            for (int k = 0; k < 9; k++)
                SendTileColor(currentTileId, 0, 0, 0, k);

            lbuttsCalibIndex++;
            wasLBUTTSPressed = false;

            if (lbuttsCalibIndex < lbuttsToCalibrate.Count)
                PromptLBUTTSCalibration();
            else
                FinishCalibration();
        }
    }

    // Rotate entire layout so topLeftId is at min X, max Y,
    // and topRightId is to the right of it (higher X, same Y).
    // If topRightId is 255 (only one tile), just put topLeftId at origin.
    private void ApplyGrossRotationFromTwoPoints(byte topLeftId, byte topRightTileId)
    {
        Vector2Int tlPos = tilePositions[topLeftId];

        int bestRotation = 0;
        float bestScore  = float.MaxValue;

        for (int rot = 0; rot < 4; rot++)
        {
            // Find bounding box under this rotation
            int minX = int.MaxValue, maxY = int.MinValue;
            foreach (Vector2Int pos in tilePositions.Values)
            {
                Vector2Int r = RotatePosition(pos, rot);
                if (r.x < minX) minX = r.x;
                if (r.y > maxY) maxY = r.y;
            }

            Vector2Int rotatedTL = RotatePosition(tlPos, rot);

            // Score 1: top-left tile should be at min X, max Y
            float tlScore = Mathf.Abs(rotatedTL.x - minX) + Mathf.Abs(rotatedTL.y - maxY);

            // Score 2: top-right tile should have higher X than top-left
            float trScore = 0f;
            if (topRightTileId != 255)
            {
                Vector2Int trPos    = tilePositions[topRightTileId];
                Vector2Int rotatedTR = RotatePosition(trPos, rot);
                // Penalize if top-right is not to the right of top-left
                trScore = rotatedTR.x <= rotatedTL.x ? 10f : 0f;
            }

            float totalScore = tlScore + trScore;

            Debug.Log($"[TileLayoutManager] Rotation {rot * 90}° tlScore={tlScore} trScore={trScore} total={totalScore}");

            if (totalScore < bestScore)
            {
                bestScore    = totalScore;
                bestRotation = rot;
            }
        }

        Debug.Log($"[TileLayoutManager] Gross rotation applied: {bestRotation * 90}°");

        Dictionary<byte, Vector2Int> newPositions = new Dictionary<byte, Vector2Int>();
        foreach (KeyValuePair<byte, Vector2Int> entry in tilePositions)
            newPositions[entry.Key] = RotatePosition(entry.Value, bestRotation);

        tilePositions = newPositions;
    }

    private void StartLBUTTSCalibrationOrFinish()
    {
        lbuttsToCalibrate.Clear();
        foreach (byte id in knownTiles.Keys)
            if (knownTiles[id].Tiletop.Type == TileTopType.LBUTTS)
                lbuttsToCalibrate.Add(id);

        lbuttsCalibIndex = 0;

        if (lbuttsToCalibrate.Count > 0)
        {
            calibState       = CalibrationState.WaitingForLBUTTS;
            wasLBUTTSPressed = false;
            PromptLBUTTSCalibration();
        }
        else
        {
            FinishCalibration();
        }
    }

    private void PromptLBUTTSCalibration()
    {
        byte tileId = lbuttsToCalibrate[lbuttsCalibIndex];
        SetStatus($"Press the top-left key on the 3x3 tile ({lbuttsCalibIndex + 1}/{lbuttsToCalibrate.Count}).");

        for (int k = 0; k < 9; k++)
            SendTileColor(tileId, 250, 150, 50, k);
    }

    private void FinishCalibration()
    {
        calibrationComplete = true;
        SetStatus("");

        bool compatible = true;
        foreach (KeyValuePair<byte, Vector2Int> entry in tilePositions)
        {
            byte       id    = entry.Key;
            Vector2Int pos   = entry.Value;
            TileState  state = knownTiles[id];

            switch (state.Tiletop.Type)
            {
                case TileTopType.BBUTT:
                    logicalPositions[id] = (pos, physicalId: id, keyIndex: 0, TileTopType.BBUTT);
                    Debug.Log($"[TileLayoutManager] Tile {id} (BBUTT) -> Grid {pos}");
                    break;

                case TileTopType.LBUTTS:
                    int[]      remap  = lbuttsKeyRemaps.ContainsKey(id) ? lbuttsKeyRemaps[id] : Remap0;
                    Vector2Int center = pos * 3;
                    for (int key = 0; key < 9; key++)
                    {
                        int        remappedKey = remap[key];
                        int        logicalId   = id * 10 + key;
                        Vector2Int logicalPos  = center + KeypadOffsets[remappedKey];
                        logicalPositions[logicalId] = (logicalPos, physicalId: id, keyIndex: key, TileTopType.LBUTTS);
                        Debug.Log($"[TileLayoutManager] Tile {id} key {key} -> remapped {remappedKey} Grid {logicalPos}");
                    }
                    break;

                case TileTopType.JOYSTICK:
                case TileTopType.PEGBOARD:
                    Debug.LogWarning($"[TileLayoutManager] Tile {id} incompatible type — skipping.");
                    compatible = false;
                    break;

                default:
                    Debug.LogWarning($"[TileLayoutManager] Tile {id} unknown type — skipping.");
                    break;
            }
        }

        if (!compatible)
            Debug.LogWarning("[TileLayoutManager] Some tiles skipped.");

        gameManager.SpawnFromLayout(logicalPositions);
    }

    private bool IsTilePressed(TileState state)
    {
        if (state.Tiletop.Type == TileTopType.BBUTT)
            return state.Tiletop.Value[0] == 1;
        if (state.Tiletop.Type == TileTopType.LBUTTS)
            return IsAnyKeyPressed(state);
        return false;
    }

    private bool IsAnyKeyPressed(TileState state)
    {
        for (int k = 0; k < 9; k++)
            if (state.Tiletop.Value[k] == 1) return true;
        return false;
    }

    private void SendTileColor(byte tileId, byte r, byte g, byte b, int key)
    {
        byte[] cmd = { tileId, (byte)TileCommandType.SET_COLOR, 4, r, g, b, (byte)key };
        UDPServer.SendData(cmd);
    }

    private void SetStatus(string msg)
    {
        if (statusText != null) statusText.text = msg;
        Debug.Log($"[TileLayoutManager] Status: {msg}");
    }

    private int LocalToWorld(int localSlot, int rotation)
    {
        return (localSlot + rotation) % 4;
    }

    private int FindBackSlot(TileState tile, byte targetId, bool isAxisA)
    {
        for (int i = 0; i < 4; i++)
        {
            bool slotIsAxisA = (i == 0 || i == 2);
            if (slotIsAxisA != isAxisA) continue;
            if (tile.Neighbours[i] == targetId) return i;
        }
        return -1;
    }

    private void PlaceTile(byte id, Vector2Int position)
    {
        tilePositions[id] = position;
        placedTiles.Add(id);
    }

    private byte GetFirstTileId()
    {
        foreach (byte id in knownTiles.Keys)
            return id;
        return 0;
    }

    private Vector2Int RotatePosition(Vector2Int pos, int rot)
{
    switch (rot % 4)
    {
        case 0: return pos;
        case 1: return new Vector2Int( pos.y, -pos.x);
        case 2: return new Vector2Int(-pos.x, -pos.y);
        case 3: return new Vector2Int(-pos.y,  pos.x);
        default: return pos;
    }
}

private int[] GetRemapForCorner(int corner)
{
    switch (corner)
    {
        case 0: return Remap0;
        case 2: return Remap90;
        case 6: return Remap270;
        case 8: return Remap180;
        default: return Remap0;
    }
}
}

