using System;
using UnityEngine;

/// <summary>
/// Giao diện Giải Đố 3 Trạm Năng Lượng Phụ (Map 7 - MS_ROOM7_POWER_NODES: Sequence & Circuit):
/// - Trạm 1 (Alpha - Circuit Routing) : Xoay nối thông mạch điện năng lượng 3x3 từ Nguồn sang Đích (Mở mảnh mã #1: [0]).
/// - Trạm 2 (Beta  - Sequence Memory) : Ghi nhớ & bấm đúng chuỗi 4 xung năng lượng phát sáng (Mở mảnh mã #2: [7]).
/// - Trạm 3 (Gamma - Circuit & Sync)  : Đóng 3 cầu dao mạch cao áp & kích hoạt tuần tự 4 pha I->II->III->IV (Mở mảnh mã #3: [4]).
/// </summary>
public class PowerNodePuzzleUI : MonoBehaviour
{
    public static PowerNodePuzzleUI Instance { get; private set; }
    public static bool IsPuzzleOpen { get; private set; } = false;

    private static readonly char[] RevealedCodeDigits = { '0', '7', '4' };

    private int activeNodeIndex = 0;
    private bool puzzleSolved = false;
    private float solvedCloseTimer = 0f;
    private string statusMessage = "";
    private Color statusColor = Color.white;
    private Action<int> onNodeSolvedCallback;

    // --- State Trạm 1: Circuit 3x3 ---
    // Mỗi ô là kiểu ống mạch: 0 = Thẳng (Ngang/Dọc), 1 = Góc vuông (L-Turn)
    // Mask hướng mở của mỗi ô (bit 0: Up, 1: Right, 2: Down, 3: Left)
    private readonly int[] circuitTileType = new int[9];
    private readonly int[] circuitTileRot = new int[9];
    private readonly bool[] circuitPowered = new bool[9];

    // --- State Trạm 2: Sequence Memory (4 nút xung) ---
    private readonly int[] targetSequence = { 1, 3, 0, 2 };
    private int sequenceInputStep = 0;
    private bool isPlayingSequenceDemo = false;
    private float sequenceDemoTimer = 0f;
    private int currentHighlightedPad = -1;
    private float manualFlashTimer = 0f;

    // --- State Trạm 3: Hybrid Circuit Breakers + Harmonic Sequence ---
    private readonly bool[] breakerClosed = new bool[3];
    private readonly int[] harmonicOrder = new int[4]; // chứa giá trị 1..4 được xáo vị trí
    private int nextHarmonicExpected = 1;

    // GUIStyles
    private GUIStyle titleStyle;
    private GUIStyle subStyle;
    private GUIStyle statusStyle;
    private GUIStyle btnStyle;
    private GUIStyle bigDigitStyle;

    void Awake()
    {
        Instance = this;
    }

    void OnDestroy()
    {
        if (Instance == this)
        {
            Instance = null;
            if (IsPuzzleOpen)
            {
                IsPuzzleOpen = false;
                PlayerController.IsInputLockedByUI = false;
            }
        }
    }

    public void OpenNodePuzzle(int nodeIndex, Action<int> onSolved)
    {
        activeNodeIndex = Mathf.Clamp(nodeIndex, 0, 2);
        onNodeSolvedCallback = onSolved;
        puzzleSolved = false;
        solvedCloseTimer = 0f;

        if (activeNodeIndex == 0)
        {
            InitCircuitPuzzle();
        }
        else if (activeNodeIndex == 1)
        {
            InitSequencePuzzle();
        }
        else
        {
            InitHybridSyncPuzzle();
        }

        IsPuzzleOpen = true;
        GameAudioManager.PlayUiOpen();
        PlayerController.IsInputLockedByUI = true;
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
    }

    public void ClosePuzzle()
    {
        if (IsPuzzleOpen && !puzzleSolved) GameAudioManager.PlayUiClose();
        IsPuzzleOpen = false;
        PlayerController.IsInputLockedByUI = false;
    }

    // =========================================================================
    // 1. TRẠM ALPHA: CIRCUIT CONDUIT 3x3
    // =========================================================================
    private void InitCircuitPuzzle()
    {
        // Đường dẫn chuẩn đi từ (row=1,col=0) [Left Input] -> (0,0) -> (0,1) -> (0,2) -> (1,2) [Right Output]
        // (1,0): Góc vuông nối Left(3) + Up(0) -> rot chuẩn = 3
        // (0,0): Góc vuông nối Down(2) + Right(1) -> rot chuẩn = 1
        // (0,1): Thẳng ngang Left(3) + Right(1) -> rot chuẩn = 1
        // (0,2): Góc vuông nối Left(3) + Down(2) -> rot chuẩn = 2
        // (1,2): Góc vuông nối Up(0) + Right(1) -> rot chuẩn = 0
        circuitTileType[0] = 1; circuitTileRot[0] = 0; // lệch 90 độ
        circuitTileType[1] = 0; circuitTileRot[1] = 0; // đang dọc -> bấm 1 lần thành ngang
        circuitTileType[2] = 1; circuitTileRot[2] = 1; // lệch 90 độ

        circuitTileType[3] = 1; circuitTileRot[3] = 2; // (row 1, col 0) đầu vào trái
        circuitTileType[4] = 0; circuitTileRot[4] = 1; // nhánh phụ giữa
        circuitTileType[5] = 1; circuitTileRot[5] = 3; // (row 1, col 2) đầu ra phải

        circuitTileType[6] = 1; circuitTileRot[6] = 1;
        circuitTileType[7] = 0; circuitTileRot[7] = 1;
        circuitTileType[8] = 1; circuitTileRot[8] = 3;

        RecalculateCircuitFlow();
        statusMessage = "Click vào các ô mạch (hoặc bấm phím 1-9) để xoay đường dây dẫn điện nối từ [NGUỒN] sang [ĐÍCH]!";
        statusColor = new Color(0.75f, 0.94f, 1f);
    }

    private int GetTileMask(int idx)
    {
        int type = circuitTileType[idx];
        int rot = ((circuitTileRot[idx] % 4) + 4) % 4;
        if (type == 0)
        {
            // 0 hoặc 2: Up(1) | Down(4) = 5; 1 hoặc 3: Right(2) | Left(8) = 10
            return (rot % 2 == 0) ? (1 | 4) : (2 | 8);
        }
        else
        {
            // L-turn: rot 0 = Up|Right (3), rot 1 = Right|Down (6), rot 2 = Down|Left (12), rot 3 = Left|Up (9)
            switch (rot)
            {
                case 0: return 1 | 2;
                case 1: return 2 | 4;
                case 2: return 4 | 8;
                default: return 8 | 1;
            }
        }
    }

    private void RotateCircuitTile(int idx)
    {
        if (puzzleSolved || idx < 0 || idx >= 9) return;
        circuitTileRot[idx] = (circuitTileRot[idx] + 1) % 4;
        GameAudioManager.PlayPuzzleStep(1.02f);
        RecalculateCircuitFlow();
    }

    private void RecalculateCircuitFlow()
    {
        for (int i = 0; i < 9; i++) circuitPowered[i] = false;

        // Nguồn đi vào ô (row=1, col=0 => idx=3) từ hướng Left (bit 3 => mask 8)
        if ((GetTileMask(3) & 8) == 0) return;

        int[] queue = new int[9];
        int head = 0, tail = 0;
        circuitPowered[3] = true;
        queue[tail++] = 3;

        int[] dRow = { -1, 0, 1, 0 };
        int[] dCol = { 0, 1, 0, -1 };
        int[] outBit = { 1, 2, 4, 8 };
        int[] oppBit = { 4, 8, 1, 2 };

        while (head < tail)
        {
            int cur = queue[head++];
            int r = cur / 3;
            int c = cur % 3;
            int mask = GetTileMask(cur);

            for (int dir = 0; dir < 4; dir++)
            {
                if ((mask & outBit[dir]) == 0) continue;
                int nr = r + dRow[dir];
                int nc = c + dCol[dir];
                if (nr < 0 || nr >= 3 || nc < 0 || nc >= 3) continue;
                int nIdx = nr * 3 + nc;
                if (circuitPowered[nIdx]) continue;
                if ((GetTileMask(nIdx) & oppBit[dir]) != 0)
                {
                    circuitPowered[nIdx] = true;
                    queue[tail++] = nIdx;
                }
            }
        }

        // Kiểm tra ô (row=1, col=2 => idx=5) đã có điện VÀ hướng ra phía Right (bit 1 => mask 2)
        if (circuitPowered[5] && (GetTileMask(5) & 2) != 0)
        {
            TriggerNodeSolved();
        }
    }

    // =========================================================================
    // 2. TRẠM BETA: SEQUENCE MEMORY (4 XUNG NĂNG LƯỢNG)
    // =========================================================================
    private void InitSequencePuzzle()
    {
        targetSequence[0] = 0;
        targetSequence[1] = 2;
        targetSequence[2] = 1;
        targetSequence[3] = 3;
        sequenceInputStep = 0;
        StartSequenceDemo();
    }

    private void StartSequenceDemo()
    {
        isPlayingSequenceDemo = true;
        sequenceDemoTimer = 0f;
        currentHighlightedPad = -1;
        statusMessage = "👀 Quan sát kỹ thứ tự 4 Xung Năng Lượng phát sáng...";
        statusColor = new Color(1f, 0.88f, 0.35f);
    }

    private void PressSequencePad(int padIdx)
    {
        if (puzzleSolved || isPlayingSequenceDemo) return;

        currentHighlightedPad = padIdx;
        manualFlashTimer = 0.25f;

        if (padIdx == targetSequence[sequenceInputStep])
        {
            sequenceInputStep++;
            if (sequenceInputStep >= targetSequence.Length)
            {
                TriggerNodeSolved();
            }
            else
            {
                GameAudioManager.PlayPuzzleStep(1.0f + sequenceInputStep * 0.06f);
                statusMessage = $"✔ Đúng xung {sequenceInputStep}/{targetSequence.Length}! Nhập tiếp xung kế tiếp...";
                statusColor = new Color(0.45f, 1f, 0.65f);
            }
        }
        else
        {
            sequenceInputStep = 0;
            GameAudioManager.PlayPuzzleError();
            statusMessage = "⚠️ Sai thứ tự xung! Đang phát lại chuỗi mẫu để bạn quan sát...";
            statusColor = new Color(1f, 0.42f, 0.38f);
            Invoke(nameof(StartSequenceDemo), 0.55f);
        }
    }

    // =========================================================================
    // 3. TRẠM GAMMA: CIRCUIT BREAKERS + HARMONIC SEQUENCE (I -> II -> III -> IV)
    // =========================================================================
    private void InitHybridSyncPuzzle()
    {
        breakerClosed[0] = false;
        breakerClosed[1] = true;
        breakerClosed[2] = false;

        harmonicOrder[0] = 3;
        harmonicOrder[1] = 1;
        harmonicOrder[2] = 4;
        harmonicOrder[3] = 2;
        nextHarmonicExpected = 1;

        statusMessage = "Bước 1: Bật cả 3 Cầu Dao [ON] -> Bước 2: Nhấn 4 Pha theo đúng thứ tự [PHA I -> II -> III -> IV]!";
        statusColor = new Color(0.85f, 0.72f, 1f);
    }

    private bool AllBreakersClosed()
    {
        return breakerClosed[0] && breakerClosed[1] && breakerClosed[2];
    }

    private void ToggleBreaker(int idx)
    {
        if (puzzleSolved) return;
        breakerClosed[idx] = !breakerClosed[idx];
        GameAudioManager.PlayPuzzleStep(breakerClosed[idx] ? 1.08f : 0.90f);
        if (!AllBreakersClosed())
        {
            nextHarmonicExpected = 1;
            statusMessage = "⚡ Hãy gạt cả 3 Cầu Dao Mạch sang trạng thái [ĐÓNG MẠCH - ON]!";
            statusColor = new Color(1f, 0.82f, 0.35f);
        }
        else
        {
            statusMessage = "✔ Đã thông 3 Cầu Dao! Giờ hãy bấm lần lượt [PHA I] -> [PHA II] -> [PHA III] -> [PHA IV]!";
            statusColor = new Color(0.45f, 1f, 0.68f);
        }
    }

    private void PressHarmonicButton(int slotIdx)
    {
        if (puzzleSolved) return;
        if (!AllBreakersClosed())
        {
            GameAudioManager.PlayPuzzleError();
            statusMessage = "⚠️ Chưa có áp! Hãy bật đủ cả 3 Cầu Dao phía trên sang [ON] trước!";
            statusColor = new Color(1f, 0.45f, 0.38f);
            return;
        }

        int phaseNum = harmonicOrder[slotIdx];
        if (phaseNum == nextHarmonicExpected)
        {
            nextHarmonicExpected++;
            if (nextHarmonicExpected > 4)
            {
                TriggerNodeSolved();
            }
            else
            {
                GameAudioManager.PlayPuzzleStep(1.0f + phaseNum * 0.06f);
                statusMessage = $"✔ Đã đồng bộ Pha {phaseNum}/4! Hãy nhấn tiếp Pha {nextHarmonicExpected}...";
                statusColor = new Color(0.45f, 1f, 0.68f);
            }
        }
        else
        {
            nextHarmonicExpected = 1;
            GameAudioManager.PlayPuzzleError();
            statusMessage = "⚠️ Ngược pha cộng hưởng! Hãy bấm lại từ [PHA I] theo thứ tự tăng dần!";
            statusColor = new Color(1f, 0.42f, 0.38f);
        }
    }

    private void TriggerNodeSolved()
    {
        if (puzzleSolved) return;
        puzzleSolved = true;
        solvedCloseTimer = 1.05f;
        GameAudioManager.PlayPuzzleSuccess();
        char codeChar = RevealedCodeDigits[activeNodeIndex];
        statusMessage = $"⚡ TRẠM {activeNodeIndex + 1} ĐÃ CẤP ĐIỆN! Mã Khởi Động Mảnh #{activeNodeIndex + 1}: [ {codeChar} ]";
        statusColor = new Color(0.32f, 1f, 0.65f);
    }

    void Update()
    {
        if (!IsPuzzleOpen) return;

        if (InputCompat.GetKeyDown(KeyCode.Escape) && !puzzleSolved)
        {
            CancelInvoke(nameof(StartSequenceDemo));
            ClosePuzzle();
            return;
        }

        if (puzzleSolved)
        {
            solvedCloseTimer -= Time.deltaTime;
            if (solvedCloseTimer <= 0f)
            {
                int solvedIdx = activeNodeIndex;
                Action<int> cb = onNodeSolvedCallback;
                ClosePuzzle();
                cb?.Invoke(solvedIdx);
            }
            return;
        }

        if (activeNodeIndex == 0)
        {
            for (int k = 0; k < 9; k++)
            {
                if (InputCompat.GetKeyDown(KeyCode.Alpha1 + k))
                {
                    RotateCircuitTile(k);
                }
            }
        }
        else if (activeNodeIndex == 1)
        {
            if (isPlayingSequenceDemo)
            {
                sequenceDemoTimer += Time.deltaTime;
                int step = Mathf.FloorToInt(sequenceDemoTimer / 0.58f);
                float sub = sequenceDemoTimer - step * 0.58f;
                if (step < targetSequence.Length)
                {
                    currentHighlightedPad = sub < 0.40f ? targetSequence[step] : -1;
                }
                else
                {
                    isPlayingSequenceDemo = false;
                    currentHighlightedPad = -1;
                    statusMessage = "🎹 Đến lượt bạn! Nhấn đúng 4 Xung theo thứ tự vừa nhấp nháy (Chuột hoặc phím 1-4)!";
                    statusColor = new Color(0.75f, 0.95f, 1f);
                }
            }
            else
            {
                if (manualFlashTimer > 0f)
                {
                    manualFlashTimer -= Time.deltaTime;
                    if (manualFlashTimer <= 0f) currentHighlightedPad = -1;
                }
                for (int k = 0; k < 4; k++)
                {
                    if (InputCompat.GetKeyDown(KeyCode.Alpha1 + k))
                    {
                        PressSequencePad(k);
                    }
                }
            }
        }
    }

    private void EnsureStyles()
    {
        if (titleStyle != null) return;

        titleStyle = new GUIStyle(GUI.skin.label)
        {
            alignment = TextAnchor.MiddleCenter,
            fontStyle = FontStyle.Bold,
            fontSize = 14
        };
        titleStyle.normal.textColor = new Color(0.38f, 0.95f, 1f);

        subStyle = new GUIStyle(GUI.skin.label)
        {
            alignment = TextAnchor.MiddleCenter,
            fontStyle = FontStyle.Normal,
            fontSize = 10,
            richText = true
        };
        subStyle.normal.textColor = new Color(0.84f, 0.90f, 0.96f);

        statusStyle = new GUIStyle(GUI.skin.label)
        {
            alignment = TextAnchor.MiddleCenter,
            fontStyle = FontStyle.Bold,
            fontSize = 11,
            wordWrap = true
        };

        btnStyle = new GUIStyle(GUI.skin.button)
        {
            alignment = TextAnchor.MiddleCenter,
            fontStyle = FontStyle.Bold,
            fontSize = 12
        };
        btnStyle.normal.textColor = Color.white;

        bigDigitStyle = new GUIStyle(GUI.skin.label)
        {
            alignment = TextAnchor.MiddleCenter,
            fontStyle = FontStyle.Bold,
            fontSize = 15
        };
        bigDigitStyle.normal.textColor = Color.white;
    }

    void OnGUI()
    {
        if (!IsPuzzleOpen) return;
        EnsureStyles();

        float uiScale = Mathf.Max(1f, Screen.height / 540f);
        Matrix4x4 prev = GUI.matrix;
        GUI.matrix = Matrix4x4.TRS(Vector3.zero, Quaternion.identity, new Vector3(uiScale, uiScale, 1f));

        float vW = Screen.width / uiScale;
        float vH = Screen.height / uiScale;

        GUI.color = new Color(0f, 0f, 0f, 0.68f);
        GUI.DrawTexture(new Rect(0, 0, vW, vH), Texture2D.whiteTexture);

        float winW = 460f;
        float winH = 292f;
        float wx = (vW - winW) * 0.5f;
        float wy = (vH - winH) * 0.5f;

        Color borderCol = puzzleSolved
            ? new Color(0.28f, 1f, 0.62f, 0.96f)
            : new Color(0.22f, 0.88f, 1f, 0.95f);

        GUI.color = borderCol;
        GUI.DrawTexture(new Rect(wx - 2f, wy - 2f, winW + 4f, winH + 4f), Texture2D.whiteTexture);
        GUI.color = new Color(0.05f, 0.09f, 0.15f, 0.97f);
        GUI.DrawTexture(new Rect(wx, wy, winW, winH), Texture2D.whiteTexture);
        GUI.color = Color.white;

        if (!puzzleSolved && GUI.Button(new Rect(wx + winW - 34f, wy + 8f, 26f, 22f), "X"))
        {
            CancelInvoke(nameof(StartSequenceDemo));
            ClosePuzzle();
            GUI.matrix = prev;
            return;
        }

        string[] nodeTitles =
        {
            "⚡ TRẠM NĂNG LƯỢNG PHỤ #1 (ALPHA — CIRCUIT CONDUIT)",
            "⚡ TRẠM NĂNG LƯỢNG PHỤ #2 (BETA — SEQUENCE PULSE)",
            "⚡ TRẠM NĂNG LƯỢNG PHỤ #3 (GAMMA — CIRCUIT & PHASE SYNC)"
        };
        GUI.Label(new Rect(wx + 16f, wy + 10f, winW - 32f, 22f), nodeTitles[activeNodeIndex], titleStyle);

        if (activeNodeIndex == 0)
        {
            DrawCircuitPuzzleBody(wx, wy, winW);
        }
        else if (activeNodeIndex == 1)
        {
            DrawSequencePuzzleBody(wx, wy, winW);
        }
        else
        {
            DrawHybridSyncBody(wx, wy, winW);
        }

        statusStyle.normal.textColor = statusColor;
        GUI.Label(new Rect(wx + 18f, wy + winH - 42f, winW - 36f, 34f), statusMessage, statusStyle);

        GUI.matrix = prev;
    }

    private void DrawCircuitPuzzleBody(float wx, float wy, float winW)
    {
        GUI.Label(new Rect(wx + 16f, wy + 32f, winW - 32f, 18f),
            "Xoay các nút ống dẫn để dòng điện <color=#44ff99><b>XANH</b></color> truyền từ <b>[⚡ NGUỒN]</b> sang <b>[🔋 LÕI CHÍNH]</b>", subStyle);

        float cell = 56f;
        float gap = 6f;
        float gridW = cell * 3f + gap * 2f;
        float gx = wx + (winW - gridW) * 0.5f;
        float gy = wy + 60f;

        // Cực Nguồn bên trái (hàng giữa row=1)
        Rect srcRect = new Rect(gx - 84f, gy + (cell + gap) + 12f, 76f, 32f);
        GUI.color = new Color(0.16f, 0.85f, 0.50f, 0.95f);
        GUI.DrawTexture(srcRect, Texture2D.whiteTexture);
        GUI.color = Color.white;
        GUI.Label(srcRect, "⚡ NGUỒN ->", subStyle);

        // Cực Đích bên phải (hàng giữa row=1)
        Rect dstRect = new Rect(gx + gridW + 8f, gy + (cell + gap) + 12f, 82f, 32f);
        GUI.color = puzzleSolved ? new Color(0.20f, 0.95f, 0.55f, 0.98f) : new Color(0.25f, 0.30f, 0.38f, 0.95f);
        GUI.DrawTexture(dstRect, Texture2D.whiteTexture);
        GUI.color = Color.white;
        GUI.Label(dstRect, puzzleSolved ? "✔ ĐÃ CẤP!" : "-> 🔋 ĐÍCH", subStyle);

        for (int r = 0; r < 3; r++)
        {
            for (int c = 0; c < 3; c++)
            {
                int idx = r * 3 + c;
                Rect cr = new Rect(gx + c * (cell + gap), gy + r * (cell + gap), cell, cell);

                GUI.color = circuitPowered[idx]
                    ? new Color(0.08f, 0.28f, 0.22f, 0.98f)
                    : new Color(0.12f, 0.16f, 0.22f, 0.98f);
                GUI.DrawTexture(cr, Texture2D.whiteTexture);

                GUI.color = circuitPowered[idx]
                    ? new Color(0.32f, 1f, 0.65f, 0.9f)
                    : new Color(0.35f, 0.45f, 0.58f, 0.8f);
                GUI.Box(cr, "");

                // Vẽ thanh dây dẫn theo mask 4 hướng (Up=1, Right=2, Down=4, Left=8)
                int mask = GetTileMask(idx);
                Color wireCol = circuitPowered[idx]
                    ? new Color(0.25f, 1f, 0.68f, 1f)
                    : new Color(0.55f, 0.68f, 0.82f, 0.95f);
                GUI.color = wireCol;

                float cx = cr.x + cell * 0.5f;
                float cy = cr.y + cell * 0.5f;
                float thick = 8f;
                GUI.DrawTexture(new Rect(cx - thick * 0.5f, cy - thick * 0.5f, thick, thick), Texture2D.whiteTexture);

                if ((mask & 1) != 0) // Up
                    GUI.DrawTexture(new Rect(cx - thick * 0.5f, cr.y + 4f, thick, cell * 0.5f - 4f), Texture2D.whiteTexture);
                if ((mask & 2) != 0) // Right
                    GUI.DrawTexture(new Rect(cx, cy - thick * 0.5f, cell * 0.5f - 4f, thick), Texture2D.whiteTexture);
                if ((mask & 4) != 0) // Down
                    GUI.DrawTexture(new Rect(cx - thick * 0.5f, cy, thick, cell * 0.5f - 4f), Texture2D.whiteTexture);
                if ((mask & 8) != 0) // Left
                    GUI.DrawTexture(new Rect(cr.x + 4f, cy - thick * 0.5f, cell * 0.5f - 4f, thick), Texture2D.whiteTexture);

                GUI.color = new Color(1f, 1f, 1f, 0.01f);
                if (GUI.Button(cr, ""))
                {
                    RotateCircuitTile(idx);
                }
                GUI.color = Color.white;
            }
        }
    }

    private void DrawSequencePuzzleBody(float wx, float wy, float winW)
    {
        GUI.Label(new Rect(wx + 16f, wy + 32f, winW - 32f, 18f),
            $"Ghi nhớ & lặp lại chính xác chuỗi <b>4 Xung Năng Lượng</b> — Tiến độ: <color=#55ff99><b>{sequenceInputStep}/4</b></color>", subStyle);

        Color[] padCols =
        {
            new Color(0.15f, 0.85f, 1.0f),
            new Color(1.0f, 0.76f, 0.18f),
            new Color(0.22f, 0.95f, 0.52f),
            new Color(0.82f, 0.35f, 1.0f)
        };
        string[] padLabels = { "[1] XUNG LAM", "[2] XUNG VÀNG", "[3] XUNG LỤC", "[4] XUNG TÍM" };

        float padW = 172f;
        float padH = 56f;
        float startX = wx + (winW - (padW * 2f + 16f)) * 0.5f;
        float startY = wy + 64f;

        for (int i = 0; i < 4; i++)
        {
            int r = i / 2;
            int c = i % 2;
            Rect pr = new Rect(startX + c * (padW + 16f), startY + r * (padH + 14f), padW, padH);

            bool lit = (currentHighlightedPad == i) || puzzleSolved;
            Color baseC = padCols[i];
            GUI.color = lit ? Color.Lerp(baseC, Color.white, 0.38f) : baseC * 0.36f;
            GUI.DrawTexture(pr, Texture2D.whiteTexture);

            GUI.color = lit ? Color.white : baseC;
            GUI.Box(pr, "");

            GUI.color = new Color(1f, 1f, 1f, 0.02f);
            if (!isPlayingSequenceDemo && !puzzleSolved && GUI.Button(pr, ""))
            {
                PressSequencePad(i);
            }
            GUI.color = Color.white;
            GUI.Label(pr, padLabels[i], bigDigitStyle);
        }

        if (!isPlayingSequenceDemo && !puzzleSolved)
        {
            GUI.backgroundColor = new Color(0.22f, 0.55f, 0.85f);
            if (GUI.Button(new Rect(wx + (winW - 170f) * 0.5f, wy + 206f, 170f, 28f), "🔄 Xem lại chuỗi mẫu", btnStyle))
            {
                sequenceInputStep = 0;
                StartSequenceDemo();
            }
            GUI.backgroundColor = Color.white;
        }
    }

    private void DrawHybridSyncBody(float wx, float wy, float winW)
    {
        GUI.Label(new Rect(wx + 16f, wy + 32f, winW - 32f, 18f),
            "Đóng đủ <b>3 Cầu Dao [ON]</b> sau đó kích hoạt tuần tự <b>PHA I -> PHA II -> PHA III -> PHA IV</b>", subStyle);

        // Hàng trên: 3 Cầu Dao Mạch Điện
        float bw = 118f;
        float bxStart = wx + (winW - (bw * 3f + 20f)) * 0.5f;
        float by = wy + 64f;

        for (int i = 0; i < 3; i++)
        {
            Rect br = new Rect(bxStart + i * (bw + 10f), by, bw, 46f);
            bool on = breakerClosed[i];
            GUI.backgroundColor = on ? new Color(0.18f, 0.86f, 0.48f) : new Color(0.68f, 0.24f, 0.24f);
            string label = on ? $"⚡ CẦU DAO {i + 1}: ON" : $"○ CẦU DAO {i + 1}: OFF";
            if (GUI.Button(br, label, btnStyle))
            {
                ToggleBreaker(i);
            }
        }
        GUI.backgroundColor = Color.white;

        // Hàng dưới: 4 Nút Pha Cộng Hưởng
        string[] romans = { "", "PHA I", "PHA II", "PHA III", "PHA IV" };
        float pw = 92f;
        float pxStart = wx + (winW - (pw * 4f + 30f)) * 0.5f;
        float py = wy + 136f;

        for (int i = 0; i < 4; i++)
        {
            int pNum = harmonicOrder[i];
            bool done = AllBreakersClosed() && (pNum < nextHarmonicExpected || puzzleSolved);
            Rect pr = new Rect(pxStart + i * (pw + 10f), py, pw, 64f);

            GUI.backgroundColor = done
                ? new Color(0.20f, 0.90f, 0.55f)
                : (AllBreakersClosed() ? new Color(0.24f, 0.56f, 0.92f) : new Color(0.28f, 0.32f, 0.38f));

            if (GUI.Button(pr, done ? $"✔ {romans[pNum]}" : romans[pNum], btnStyle))
            {
                PressHarmonicButton(i);
            }
        }
        GUI.backgroundColor = Color.white;
    }
}
