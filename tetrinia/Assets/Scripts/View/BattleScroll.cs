using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using Tetrinia.Battle;
using Tetrinia.Village;

namespace Tetrinia.View
{
    /// <summary>
    /// 맵 위 전투의 조작판. 전투 중인 유닛을 클릭하면 화면 아래에 펼쳐진다. 그림은 아직 없어서 전부 색 박스다(자리와 기능만).
    /// 왼쪽부터: 끝 장식 → 원형 초상화(고리의 오른쪽 반은 체력, 왼쪽 반은 마나) → 석상(아군은 기도하는 신자, 적은 몬스터) → 판 두 장 → 끝 장식.
    /// 앞쪽 판(위, 밝은 판): 타일을 끼우는 소켓 10칸. 맨 왼쪽의 한 칸은 지금 실행 중인 타일의 자리이고, 판에서 가장 왼쪽에 있는 타일의 테두리가 빛난다.
    ///   여러 칸짜리 타일은 첫 칸에 카드가, 뒤따르는 칸에는 같은 카드가 탁한 색으로 같이 끼워진다.
    /// 뒤쪽 판(아래, 어두운 판): 손패. 칸막이 왼쪽은 이동 타일, 오른쪽은 일반 타일이다. 칸막이를 끌어 두 칸의 폭을 바꾸고(유닛마다 기억),
    ///   두 칸은 마우스 휠로 따로 스크롤된다.
    /// 카드의 왼쪽 위에는 대기 코스트(초), 오른쪽 위에는 마나 코스트. 마나가 모자라면 소켓에 끼울 수 없다(끼운 타일의 마나는 예약된다).
    /// 앞쪽 판의 타일에 마우스를 올리면 그 타일이 닿을 칸(이동은 도착할 칸, 공격은 맞는 칸)이 맵 위에 반투명한 빨간색으로 보인다.
    /// 적은 좌우를 뒤집어 초상화가 오른쪽에 오고 소켓도 오른쪽에서 왼쪽으로 흐른다. 열어도 시간은 멈추지 않는다.
    /// 계시(G)를 내린 아군만 직접 조작할 수 있다: 손패를 소켓으로 끌어다 놓기, 클릭하면 가장 앞 빈칸에 놓기, 소켓의 타일을 클릭하면 손으로 되돌리기.
    /// 이동 타일은 손패에서는 쓰임새가 없는 빈 타일이고, 소켓에 끼우면 위에 ← / 점프 / → 버튼이 떠서 고른다(소켓의 이동 타일을 다시 클릭하면 또 뜬다,
    /// 오른쪽 클릭은 앞·뒤·점프를 차례로 바꾸는 지름길). 손으로 돌리려면 소켓 밖으로 끌어낸다.
    /// </summary>
    public class BattleScroll
    {
        // 화면 고정 좌표 (화면 가운데가 0, 세로 22.5칸). 아군 기준이며 적은 x를 뒤집는다
        const float PanelY = -8.75f, PanelH = 5.0f;                       // 판 전체의 바탕 (화면 맨 아래까지)
        const float TitleY = -5.85f, TitleH = 0.8f;
        const float BoardX0 = -12.6f, BoardX1 = 16.75f, BoardW = BoardX1 - BoardX0;
        const float FrontY = -7.5f, FrontH = 2.2f;                        // 앞쪽 판 (소켓)
        const float BackY = -9.9f, BackH = 2.3f;                          // 뒤쪽 판 (손패)
        const float CellW = 2.5f, CellH = 1.9f, CellPitch = 2.66f, LeadX = BoardX0 + 0.1f + CellW / 2f;
        const float HandW = 2.3f, HandH = 1.9f, HandPitch = 2.42f, HandPad = 0.2f;
        const float DividerW = 0.3f, SplitMin = 2.8f, SplitMax = BoardW - DividerW - 2.8f;
        const float CircleX = -17.3f, CircleY = -8.75f, CircleD = 4.7f;
        const float StatueX = -13.8f, StatueW = 2.1f;

        static readonly Color PanelColor = new Color(0.16f, 0.15f, 0.16f, 0.97f);
        static readonly Color FrontColor = new Color(0.87f, 0.80f, 0.66f, 1f);
        static readonly Color BackColor = new Color(0.27f, 0.26f, 0.27f, 1f);
        static readonly Color OrnamentColor = new Color(0.36f, 0.34f, 0.36f, 1f);
        static readonly Color StatueColor = new Color(0.52f, 0.52f, 0.54f, 1f);
        static readonly Color Ink = new Color(0.18f, 0.12f, 0.08f, 1f);
        static readonly Color Empty = new Color(0.70f, 0.62f, 0.48f, 1f);
        static readonly Color Locked = new Color(0.42f, 0.37f, 0.30f, 1f);
        static readonly Color RevelationColor = new Color(0.35f, 0.95f, 1f, 1f);
        static readonly Color GlowColor = new Color(1f, 0.85f, 0.3f, 1f);

        public Encounter Fight { get; private set; }
        public BattleUnit Unit { get; private set; }
        public bool IsOpen { get { return Unit != null; } }

        /// <summary>맵에 띄울 짧은 알림 (MapController가 가져가서 비운다).</summary>
        public string Notice;

        /// <summary>초상화 그리기 (MapController가 넣어 준다): 칸, 교전, 유닛.</summary>
        public Action<Rect, Encounter, BattleUnit> DrawPortrait;

        struct HandSlot { public BattleTile Tile; public Rect Rect, Pane; }

        BattleTile dragTile;
        Vector2 dragOffset;
        bool dragMoved;
        Vector2 pressGui;
        bool dragFromSocket;
        int dragSocket = -1;          // 소켓에서 집은 타일이 있던 칸
        BattleTile pickTile;          // 쓰임새 버튼(← / 점프 / →)이 떠 있는 이동 타일
        bool dividerDrag;             // 칸막이를 끌고 있다
        float scrollMove, scrollOther, maxScrollMove, maxScrollOther;    // 뒤쪽 판 두 칸의 스크롤 (칸 단위)

        /// <summary>칸막이 자리(뒤쪽 판 왼쪽 끝에서의 거리). 유닛마다 따로 기억한다 (게임을 끄면 사라진다).</summary>
        static readonly Dictionary<string, float> splits = new Dictionary<string, float>();

        Texture2D ringTex;
        Color32[] ringPx;
        int ringKey = -1;

        float Mirror { get { return Unit != null && !Unit.IsAlly ? -1f : 1f; } }

        public void Open(Encounter e, BattleUnit u)
        {
            Fight = e; Unit = u;
            dragTile = null; pickTile = null; dividerDrag = false;
            scrollMove = 0f; scrollOther = 0f;
        }

        public void Close()
        {
            Fight = null; Unit = null; dragTile = null; pickTile = null; dividerDrag = false;
        }

        /// <summary>교전이 끝났거나 유닛이 쓰러졌으면 닫는다.</summary>
        public void Validate()
        {
            if (Unit == null) return;
            if (Fight == null || Fight.Finished || Unit.Dead) Close();
        }

        // ───────── 자리 ─────────

        Rect R(float x, float y, float w, float h) { return Ui.HudRect(x * Mirror, y, w, h); }

        /// <summary>화면의 x 픽셀을 이 판의 가로 좌표(아군 기준)로.</summary>
        float HudX(float px) { return (px - Screen.width / 2f) / Ui.PixelsPerUnitHud * Mirror; }

        Rect PanelRect() { var a = Ui.HudRect(0f, PanelY, 1f, PanelH); return new Rect(0f, a.y, Screen.width, a.height); }
        Rect TitleRect() { return Ui.HudRect(0f, TitleY, 39.6f, TitleH); }
        Rect RevelationButton() { return Ui.HudRect(11.6f, TitleY, 6.4f, 0.72f); }
        Rect CloseButton() { return Ui.HudRect(17.6f, TitleY, 4.0f, 0.72f); }
        Rect FrontRect() { return R((BoardX0 + BoardX1) / 2f, FrontY, BoardW, FrontH); }
        Rect BackRect() { return R((BoardX0 + BoardX1) / 2f, BackY, BoardW, BackH); }
        Rect CircleRect() { return R(CircleX, CircleY, CircleD, CircleD); }
        Rect StatueRect() { return R(StatueX, PanelY, StatueW, PanelH - 0.4f); }

        /// <summary>앞쪽 판의 맨 왼쪽 칸: 지금 실행 중인 타일의 자리.</summary>
        Rect LeadRect() { return R(LeadX, FrontY, CellW, CellH); }
        Rect SocketRect(int i) { return R(LeadX + (i + 1) * CellPitch, FrontY, CellW, CellH); }

        string SplitKey { get { return (Unit.IsAlly ? "a:" : "e:") + Unit.Def.Name; } }

        float Split
        {
            get
            {
                float s;
                if (!splits.TryGetValue(SplitKey, out s)) s = HandPad * 2f + Mathf.Max(1, Unit.Def.Speed) * HandPitch;
                return Mathf.Clamp(s, SplitMin, SplitMax);
            }
            set { splits[SplitKey] = Mathf.Clamp(value, SplitMin, SplitMax); }
        }

        Rect MovePane() { float s = Split; return R(BoardX0 + s / 2f, BackY, s, BackH); }
        Rect OtherPane() { float x0 = BoardX0 + Split + DividerW; return R((x0 + BoardX1) / 2f, BackY, BoardX1 - x0, BackH); }
        Rect DividerRect() { return R(BoardX0 + Split + DividerW / 2f, BackY, DividerW, BackH); }

        static float ContentWidth(int n) { return n <= 0 ? 0f : HandPad * 2f + (n - 1) * HandPitch + HandW; }

        /// <summary>손패(소켓에 놓이지 않은 타일)와 각 타일의 자리. 이동 타일은 칸막이 왼쪽 칸, 나머지는 오른쪽 칸에 스크롤만큼 밀려 놓인다.</summary>
        List<HandSlot> HandSlots()
        {
            var list = new List<HandSlot>();
            int moves = 0, others = 0;
            for (int i = 0; i < Unit.Hand.Count; i++)
            {
                if (Unit.Hand[i].Placed) continue;
                if (Unit.Hand[i].IsMove) moves++; else others++;
            }
            float split = Split;
            maxScrollMove = Mathf.Max(0f, ContentWidth(moves) - split);
            maxScrollOther = Mathf.Max(0f, ContentWidth(others) - (BoardW - split - DividerW));
            scrollMove = Mathf.Clamp(scrollMove, 0f, maxScrollMove);
            scrollOther = Mathf.Clamp(scrollOther, 0f, maxScrollOther);
            Rect mp = MovePane(), op = OtherPane();
            int mi = 0, oi = 0;
            for (int i = 0; i < Unit.Hand.Count; i++)
            {
                var t = Unit.Hand[i];
                if (t.Placed) continue;
                float x;
                if (t.IsMove) x = BoardX0 + HandPad + HandW / 2f + (mi++) * HandPitch - scrollMove;
                else x = BoardX0 + split + DividerW + HandPad + HandW / 2f + (oi++) * HandPitch - scrollOther;
                list.Add(new HandSlot { Tile = t, Rect = R(x, BackY, HandW, HandH), Pane = t.IsMove ? mp : op });
            }
            return list;
        }

        /// <summary>마우스가 조작판 위에 있는지 (그 클릭은 맵으로 가지 않는다).</summary>
        public bool Contains(Vector2 gui)
        {
            if (!IsOpen) return false;
            return PanelRect().Contains(gui) || TitleRect().Contains(gui);
        }

        /// <summary>지금 마우스가 조작판 위에 있는지 (맵이 휠 확대를 건너뛸 때 쓴다).</summary>
        public bool MouseOver()
        {
            Vector2 gui, wp;
            return IsOpen && Ui.MousePosition(out gui, out wp) && Contains(gui);
        }

        bool CanEdit { get { return Unit != null && Unit.IsAlly && Unit.PlayerControlled && !Unit.Dead; } }

        // ───────── 입력 ─────────

        /// <summary>조작판의 입력. 입력을 썼으면 true (맵은 이 프레임의 클릭을 무시한다).</summary>
        public bool HandleInput(Mouse mouse, Keyboard kb)
        {
            if (!IsOpen) return false;
            if (kb != null)
            {
                if (kb.escapeKey.wasPressedThisFrame) { Close(); return true; }
                if (kb.gKey.wasPressedThisFrame) { ToggleRevelation(); return true; }
            }
            if (mouse == null) return false;
            Vector2 gui, wp;
            if (!Ui.MousePosition(out gui, out wp)) return false;
            bool inside = Contains(gui);

            // 휠: 마우스가 올라가 있는 쪽 칸만 스크롤한다
            float wheel = mouse.scroll.ReadValue().y;
            if (Mathf.Abs(wheel) > 0.01f && inside)
            {
                float step = wheel > 0f ? -HandPitch : HandPitch;
                if (MovePane().Contains(gui)) scrollMove += step;
                else if (OtherPane().Contains(gui)) scrollOther += step;
                HandSlots();          // 범위를 넘지 않게 맞춘다
            }

            // 칸막이를 끄는 중
            if (dividerDrag)
            {
                if (!mouse.leftButton.isPressed) dividerDrag = false;
                else Split = HudX(gui.x) - BoardX0 - DividerW / 2f;
                return true;
            }

            // 끌고 있는 타일
            if (dragTile != null)
            {
                if ((gui - pressGui).magnitude > 6f) dragMoved = true;
                if (mouse.leftButton.wasReleasedThisFrame) { Drop(gui); }
                return true;
            }

            if (mouse.rightButton.wasPressedThisFrame && inside)
            {
                var t = TileUnder(gui);
                if (t != null && t.IsMove && t.Placed)
                {
                    if (CanEdit) Unit.CycleMove(t);
                    else Notice = EditHint();
                }
                return true;
            }
            if (!PickValid) pickTile = null;
            if (mouse.leftButton.wasPressedThisFrame && pickTile != null)
            {
                // 쓰임새 버튼 (← / 점프 / →)
                var buttons = PickRects();
                for (int i = 0; i < buttons.Length; i++)
                    if (buttons[i].Contains(gui)) { Unit.ChooseMove(pickTile, PickMode(i)); pickTile = null; return true; }
                pickTile = null;          // 다른 곳을 누르면 버튼이 닫힌다 (그 클릭은 아래에서 그대로 처리한다)
            }
            if (!mouse.leftButton.wasPressedThisFrame) return inside;
            if (!inside) return false;

            if (CloseButton().Contains(gui)) { Close(); return true; }
            if (Unit.IsAlly && RevelationButton().Contains(gui)) { ToggleRevelation(); return true; }

            // 칸막이: 막대보다 조금 넉넉하게 잡힌다
            var div = DividerRect();
            div.xMin -= 6f; div.xMax += 6f;
            if (div.Contains(gui)) { dividerDrag = true; return true; }

            var tile = TileUnder(gui);
            if (tile == null) return true;
            if (!CanEdit) { Notice = EditHint(); return true; }
            if (tile == Unit.Current) { Notice = "실행 중인 타일은 끝날 때까지 바꿀 수 없습니다"; return true; }

            dragTile = tile;
            dragFromSocket = tile.Placed;
            dragSocket = tile.Socket;
            dragMoved = false;
            pressGui = gui;
            Rect from = tile.Placed ? SocketRect(tile.Socket) : RectOfHand(tile);
            dragOffset = new Vector2(from.center.x - gui.x, from.center.y - gui.y);
            if (tile.Placed) Unit.Unplace(tile);           // 소켓에서 집으면 손으로 돌아온다 (그냥 클릭이면 그대로 빠진다)
            return true;
        }

        string EditHint()
        {
            if (Unit == null || !Unit.IsAlly) return "적의 계획은 볼 수만 있습니다";
            return "계시(G)를 내려야 직접 조작할 수 있습니다";
        }

        void ToggleRevelation()
        {
            if (Unit == null || !Unit.IsAlly || Fight == null) return;
            bool on = !Unit.PlayerControlled;
            Fight.Sim.SetControlled(Unit, on);
            Notice = on ? "계시: " + Unit.Def.Name + "을(를) 직접 조종합니다. 실행 중인 타일이 끝난 뒤의 소켓부터 바뀝니다."
                        : "계시를 거뒀습니다. 남은 소켓은 AI가 채웁니다.";
        }

        /// <summary>마나가 모자라면 알림을 띄우고 false.</summary>
        bool Affordable(BattleTile t)
        {
            if (Unit.CanAfford(t)) return true;
            Notice = "마나가 모자라 끼울 수 없습니다 (필요 " + t.Def.Mana + ", 쓸 수 있는 마나 " + Mathf.FloorToInt(Mathf.Max(0f, Unit.FreeMana)) + ")";
            return false;
        }

        void Drop(Vector2 gui)
        {
            var t = dragTile;
            dragTile = null;
            if (t == null || !Unit.Hand.Contains(t)) return;
            if (!dragMoved)
            {
                // 그냥 클릭: 손패의 타일은 가장 앞 빈칸으로, 소켓의 타일은 손으로 (집을 때 이미 빠졌다).
                // 소켓의 이동 타일은 손으로 돌리지 않고 제자리에 두고 쓰임새 버튼을 띄운다 (손으로 돌리려면 소켓 밖으로 끌어낸다)
                if (!dragFromSocket)
                {
                    if (!Affordable(t)) return;
                    int s = Unit.FirstFit(t);
                    if (s >= 0) { Unit.Place(t, s); OpenPick(t); }
                    else Notice = "남은 소켓이 없습니다";
                }
                else if (t.IsMove && Unit.Place(t, dragSocket)) OpenPick(t);
                else if (t.IsMove) t.MoveChosen = false;
                return;
            }
            int socket = SocketUnder(gui + dragOffset);
            if (socket < 0) { t.MoveChosen = false; return; }      // 소켓 밖에 놓으면 손으로 돌아간다 (이동 타일은 빈 타일로)
            if (!Affordable(t)) { t.MoveChosen = false; return; }
            // 여러 칸짜리는 놓은 칸이 첫 칸이 되도록, 안 맞으면 앞쪽으로 당겨서 맞춰 본다
            for (int s = socket; s >= Math.Max(0, socket - t.Def.Cost + 1); s--)
                if (Unit.Place(t, s)) { OpenPick(t); return; }
            t.MoveChosen = false;
            Notice = "그 자리에는 놓을 수 없습니다";
        }

        // ───────── 이동 타일의 쓰임새 버튼 ─────────

        /// <summary>이동 타일을 소켓에 끼웠다: 쓰임새를 아직 안 정했으면 앞으로 두고, 위에 ← / 점프 / → 버튼을 띄운다.</summary>
        void OpenPick(BattleTile t)
        {
            if (t == null || !t.IsMove || !t.Placed) return;
            if (!t.MoveChosen) Unit.ChooseMove(t, MoveMode.Forward);
            pickTile = t;
        }

        bool PickValid { get { return pickTile != null && CanEdit && Unit.Hand.Contains(pickTile) && pickTile.Placed; } }

        /// <summary>앞(상대 진영 쪽)이 화면의 오른쪽이면 +1. 교전마다 다르다.</summary>
        int ForwardOnScreen { get { return (Unit.IsAlly ? 1 : -1) * (Fight != null ? Fight.EnemySide : 1); } }

        /// <summary>버튼 세 개의 자리: 소켓에 끼운 이동 타일 바로 위, 화면 왼쪽부터 ← / 점프 / →.</summary>
        Rect[] PickRects()
        {
            var span = SocketRect(pickTile.Socket);
            float gap = 3f;
            float w = Mathf.Max((span.width - gap * 2f) / 3f, span.height * 0.62f);
            float h = span.height * 0.5f;
            float total = w * 3f + gap * 2f;
            float x0 = span.center.x - total / 2f, y = span.y - h - 4f;
            return new[] { new Rect(x0, y, w, h), new Rect(x0 + w + gap, y, w, h), new Rect(x0 + (w + gap) * 2f, y, w, h) };
        }

        /// <summary>버튼 i(0 = 화면 왼쪽, 1 = 점프, 2 = 화면 오른쪽)가 고르는 쓰임새.</summary>
        MoveMode PickMode(int i)
        {
            if (i == 1) return MoveMode.Jump;
            int screen = i == 0 ? -1 : 1;
            return screen == ForwardOnScreen ? MoveMode.Forward : MoveMode.Back;
        }

        void DrawPick()
        {
            if (!PickValid) { pickTile = null; return; }
            var buttons = PickRects();
            string[] labels = { "←", "점프 ↑", "→" };
            var on = new Color(0.95f, 0.75f, 0.25f, 0.98f);
            var off = new Color(0.22f, 0.16f, 0.11f, 0.95f);
            for (int i = 0; i < buttons.Length; i++)
            {
                bool current = pickTile.MoveChosen && pickTile.Mode == PickMode(i);
                Ui.Button(buttons[i], labels[i], current ? on : off);
            }
        }

        int SocketUnder(Vector2 gui)
        {
            for (int i = 0; i < BattleConfig.Sockets; i++)
            {
                var r = SocketRect(i);
                r.xMin -= (CellPitch - CellW) * Ui.PixelsPerUnitHud / 2f;
                r.xMax += (CellPitch - CellW) * Ui.PixelsPerUnitHud / 2f;
                r.yMin -= r.height * 0.6f; r.yMax += r.height * 0.6f;
                if (r.Contains(gui)) return i;
            }
            return -1;
        }

        Rect RectOfHand(BattleTile t)
        {
            foreach (var s in HandSlots()) if (s.Tile == t) return s.Rect;
            return new Rect();
        }

        BattleTile TileUnder(Vector2 gui)
        {
            foreach (var s in HandSlots()) if (s.Rect.Contains(gui) && s.Pane.Contains(gui)) return s.Tile;
            if (Unit.Current != null && LeadRect().Contains(gui)) return Unit.Current;
            for (int i = 0; i < BattleConfig.Sockets; i++)
            {
                var t = Unit.TileAt(i);
                if (t != null && SocketRect(i).Contains(gui)) return t;
            }
            return null;
        }

        // ───────── 그리기 (OnGUI 안에서) ─────────

        public void Draw(World world)
        {
            if (!IsOpen) return;
            var u = Unit;

            DrawHoverArea();          // 맵 위의 표시라 조작판보다 먼저 그린다

            // 제목 줄: 이름, 체력, 마나, 상태, 월드 턴 안내, 버튼
            Ui.Fill(TitleRect(), new Color(0.08f, 0.06f, 0.05f, 0.88f));
            string side = u.IsAlly ? "<color=#88DD99>아군</color>" : "<color=#FF8866>적</color>";
            string state = u.IsAlly ? (u.PlayerControlled ? "  <color=#66F2FF><b>계시 중</b></color>" : "  <color=#BBBBBB>AI가 조종</color>") : "  <color=#BBBBBB>적의 계획 (보기만)</color>";
            if (u.Guarding) state += "  <color=#9FC0FF>방어 중</color>";
            string mana = u.UsesMana ? "   <color=#8FB8FF>마나 " + Mathf.FloorToInt(Mathf.Max(0f, u.FreeMana)) + "/" + Mathf.RoundToInt(u.Def.MaxMana) + "</color>" : "";
            string beat = "  ·  다음 손패까지 " + (BattleConfig.Sockets - world.CombatBeats % BattleConfig.Sockets) + "박자";
            var tr = TitleRect();
            GUI.Label(new Rect(tr.x + 8f, tr.y, tr.width * 0.6f, tr.height),
                side + "  <b>" + u.Def.Name + "</b>   체력 " + Mathf.CeilToInt(u.Hp) + "/" + Mathf.RoundToInt(u.Def.MaxHp) + mana + state + beat, Ui.Label);
            if (u.IsAlly) Ui.Button(RevelationButton(), u.PlayerControlled ? "계시 거두기 (G)" : "계시 내리기 (G)", u.PlayerControlled ? new Color(0.15f, 0.5f, 0.6f, 0.95f) : new Color(0.25f, 0.25f, 0.3f, 0.95f));
            Ui.Button(CloseButton(), "닫기 (Esc)", new Color(0.25f, 0.25f, 0.28f, 0.95f));

            // 바탕과 양 끝 장식 (그림 자리)
            Ui.Fill(PanelRect(), PanelColor);
            Placeholder(R(-19.5f, PanelY, 1.0f, PanelH), OrnamentColor, "장식");
            Placeholder(R(18.4f, PanelY, 3.0f, PanelH), OrnamentColor, "장식");

            // 석상 (아군: 기도하는 신자, 적: 몬스터)
            Placeholder(StatueRect(), StatueColor, u.IsAlly ? "신자\n석상" : "몬스터\n석상");

            // 원형 초상화: 초상화를 그리고 그 위에 고리(체력·마나)를 덮는다. 고리 그림의 네 귀퉁이가 초상화의 모서리를 가린다
            var cr = CircleRect();
            float innerSide = cr.width * RingInner;
            var pr = new Rect(cr.center.x - innerSide / 2f, cr.center.y - innerSide / 2f, innerSide, innerSide);
            if (DrawPortrait != null) DrawPortrait(pr, Fight, u);
            GUI.DrawTexture(cr, Ring(u));

            // 판 두 장
            var front = FrontRect();
            var back = BackRect();
            Ui.Fill(front, FrontColor);
            Ui.Fill(back, BackColor);
            if (u.PlayerControlled)
            {
                var c = RevelationColor; c.a = 0.35f + 0.25f * Mathf.Sin(Time.unscaledTime * 4f);
                Ui.Fill(new Rect(front.x, front.y, front.width, 3f), c);
                Ui.Fill(new Rect(front.x, front.yMax - 3f, front.width, 3f), c);
            }

            // 앞쪽 판: 맨 왼쪽 칸(실행 중인 타일)과 소켓 10칸
            var lead = LeadRect();
            Ui.Fill(lead, Locked);
            for (int i = 0; i < BattleConfig.Sockets; i++)
            {
                var r = SocketRect(i);
                Ui.Fill(r, i < u.Busy ? Locked : Empty);
                GUI.Label(r, "<color=#8A7558>" + (i + 1) + "</color>", Ui.Small);
            }

            // 가장 왼쪽 타일의 테두리가 빛난다: 실행 중인 타일, 없으면 다음 박자에 시작할 타일
            var next = u.TileAt(0);
            if (u.Current != null) Glow(lead);
            else if (next != null && next.Socket == 0 && next != dragTile) Glow(SocketRect(0));

            if (u.Current != null)
            {
                DrawTile(lead, u.Current, 1f, false, false);
                Ui.Fill(new Rect(lead.x, lead.yMax - 5f, lead.width * u.CurrentProgress, 5f), new Color(1f, 0.9f, 0.4f, 1f));
                for (int i = 0; i < u.Busy; i++) DrawTile(SocketRect(i), u.Current, 0.6f, true, false);     // 여러 칸짜리의 남은 칸
            }
            for (int i = 0; i < u.Hand.Count; i++)
            {
                var t = u.Hand[i];
                if (!t.Placed || t == dragTile) continue;
                DrawTile(SocketRect(t.Socket), t, 1f, false, false);
                for (int k = 1; k < t.Def.Cost; k++) DrawTile(SocketRect(t.Socket + k), t, 0.6f, true, false);
            }
            // 박자 진행: 첫 소켓 아래의 얇은 막대
            var first = SocketRect(0);
            float frac = Mathf.Clamp01(world.CombatClock / BattleConfig.SocketSeconds);
            Ui.Fill(new Rect(first.x, first.yMax + 2f, first.width * frac, 3f), new Color(0.9f, 0.5f, 0.2f, 0.9f));

            // 뒤쪽 판: 손패 (칸마다 잘라서 그린다)
            var slots = HandSlots();
            DrawPane(MovePane(), slots, true);
            DrawPane(OtherPane(), slots, false);
            Color hint = new Color(1f, 1f, 1f, 0.45f);
            float split = Split;
            if (scrollMove > 0.01f) Ui.Fill(R(BoardX0 + 0.06f, BackY, 0.12f, BackH), hint);
            if (scrollMove < maxScrollMove - 0.01f) Ui.Fill(R(BoardX0 + split - 0.06f, BackY, 0.12f, BackH), hint);
            if (scrollOther > 0.01f) Ui.Fill(R(BoardX0 + split + DividerW + 0.06f, BackY, 0.12f, BackH), hint);
            if (scrollOther < maxScrollOther - 0.01f) Ui.Fill(R(BoardX1 - 0.06f, BackY, 0.12f, BackH), hint);

            // 칸막이
            var div = DividerRect();
            Ui.Fill(div, dividerDrag ? GlowColor : Color.black);
            Ui.Fill(new Rect(div.x + div.width * 0.25f, div.center.y - div.height * 0.12f, div.width * 0.5f, div.height * 0.24f), new Color(0.75f, 0.65f, 0.35f, 1f));

            // 소켓에 끼운 이동 타일의 쓰임새 버튼
            DrawPick();

            // 끌고 있는 타일은 마우스를 따라간다
            Vector2 gui, wp;
            if (dragTile != null && Ui.MousePosition(out gui, out wp))
            {
                float w = CellW * Ui.PixelsPerUnitHud, h = CellH * Ui.PixelsPerUnitHud;
                var c = gui + dragOffset;
                DrawTile(new Rect(c.x - w / 2f, c.y - h / 2f, w, h), dragTile, 1f, false, false);
            }
        }

        /// <summary>
        /// 앞쪽 판의 타일(실행 중인 타일 포함)에 마우스를 올리면, 그 타일이 닿을 칸을 맵 위에 반투명한 빨간색으로 보여 준다.
        /// 이동 타일은 도착할 칸(점프는 뜨는 높이), 공격 타일은 맞는 칸. 앞에 끼운 이동 타일만큼 옮겨 간 자리에서 계산한다(BattleSim.Preview).
        /// 원거리 공격은 적이 지금 서 있는 칸을 겨냥한 것으로 보여 준다 (실제로는 쏘기 1소켓 전의 자리를 겨냥한다).
        /// </summary>
        void DrawHoverArea()
        {
            if (Fight == null || Fight.InRuin || dragTile != null) return;
            Vector2 gui, wp;
            if (!Ui.MousePosition(out gui, out wp)) return;
            BattleTile t = null;
            if (Unit.Current != null && LeadRect().Contains(gui)) t = Unit.Current;
            else
                for (int i = 0; i < BattleConfig.Sockets && t == null; i++)
                    if (SocketRect(i).Contains(gui)) t = Unit.TileAt(i);
            int x0, x1, y0, y1;
            if (t == null || !Fight.Sim.Preview(Unit, t, out x0, out x1, out y0, out y1)) return;
            float cell = World.BattleCellWidth;
            float xa = World.CellToX(Fight, x0), xb = World.CellToX(Fight, x1);
            var r = Ui.GuiRect((xa + xb) / 2f, Fight.Y + (y0 + y1 + 1) / 2f * cell, Mathf.Abs(xb - xa) + cell, (y1 - y0 + 1) * cell);
            Ui.Fill(r, new Color(1f, 0.15f, 0.12f, 0.38f));
            var edge = new Color(1f, 0.3f, 0.25f, 0.9f);
            Ui.Fill(new Rect(r.x, r.y, r.width, 2f), edge);
            Ui.Fill(new Rect(r.x, r.yMax - 2f, r.width, 2f), edge);
            Ui.Fill(new Rect(r.x, r.y, 2f, r.height), edge);
            Ui.Fill(new Rect(r.xMax - 2f, r.y, 2f, r.height), edge);
        }

        void DrawPane(Rect pane, List<HandSlot> slots, bool moves)
        {
            GUI.BeginGroup(pane);
            for (int i = 0; i < slots.Count; i++)
            {
                var s = slots[i];
                if (s.Tile.IsMove != moves || s.Tile == dragTile) continue;
                var r = new Rect(s.Rect.x - pane.x, s.Rect.y - pane.y, s.Rect.width, s.Rect.height);
                bool poor = Unit.UsesMana && !Unit.CanAfford(s.Tile);
                DrawTile(r, s.Tile, CanEdit ? 1f : 0.75f, false, poor);
            }
            GUI.EndGroup();
        }

        void Placeholder(Rect r, Color c, string label)
        {
            Ui.Fill(r, c);
            GUI.Label(r, "<color=#1E1E22>" + label + "</color>", Ui.Small);
        }

        void Glow(Rect r)
        {
            var c = GlowColor; c.a = 0.55f + 0.45f * Mathf.Sin(Time.unscaledTime * 5f);
            float m = 5f;
            Ui.Fill(new Rect(r.x - m, r.y - m, r.width + m * 2f, r.height + m * 2f), c);
        }

        /// <summary>
        /// 카드 한 장. follow: 여러 칸짜리 타일의 뒤따르는 칸(탁한 색, 코스트 표시 없음). poor: 마나가 모자라 끼울 수 없다.
        /// 왼쪽 위 = 대기 코스트(초), 오른쪽 위 = 마나 코스트.
        /// </summary>
        void DrawTile(Rect r, BattleTile t, float bright, bool follow, bool poor)
        {
            if (poor) bright *= 0.55f;
            var c = new Color(t.Def.R * bright, t.Def.G * bright, t.Def.B * bright, 1f);
            if (follow) c = Color.Lerp(c, new Color(0.45f, 0.42f, 0.40f, 1f), 0.45f);
            Ui.Fill(r, Ink);
            Ui.Fill(new Rect(r.x + 2f, r.y + 2f, r.width - 4f, r.height - 4f), c);
            string label = t.IsMove ? MoveLabel(t) : t.Def.Name;
            var body = new Rect(r.x, r.y + r.height * 0.22f, r.width, r.height * 0.78f);
            GUI.Label(body, "<color=" + (follow ? "#4A3A30" : "#20140C") + ">" + label + "</color>", Ui.Small);
            if (follow) return;

            float b = r.height * 0.34f;
            var wait = new Rect(r.x + 2f, r.y + 2f, b, b);
            Ui.Fill(wait, new Color(0.22f, 0.15f, 0.10f, 1f));
            GUI.Label(wait, "<color=#FFE9B0><b>" + t.Def.Cost + "</b></color>", Ui.Small);
            if (t.Def.Mana > 0)
            {
                var mana = new Rect(r.xMax - 2f - b, r.y + 2f, b, b);
                Ui.Fill(mana, poor ? new Color(0.65f, 0.18f, 0.18f, 1f) : new Color(0.16f, 0.32f, 0.72f, 1f));
                GUI.Label(mana, "<color=#FFFFFF><b>" + t.Def.Mana + "</b></color>", Ui.Small);
            }
        }

        /// <summary>이동 타일의 쓰임새를 화면 방향 화살표로. 손패에 있거나 아직 정하지 않은 이동 타일은 그냥 '이동'.</summary>
        string MoveLabel(BattleTile t)
        {
            if (!t.MoveChosen || (!t.Placed && t != Unit.Current)) return "이동";
            if (t.IsJump) return "점프 ↑";
            int dir = t.IsForward ? ForwardOnScreen : -ForwardOnScreen;
            return dir > 0 ? "이동 →" : "← 이동";
        }

        // ───────── 초상화 고리 (체력·마나) ─────────

        const int RingN = 96;
        const float RingInner = 0.76f;        // 고리 안쪽 지름 ÷ 바깥 지름

        /// <summary>
        /// 고리 그림: 원 밖은 바탕색, 고리는 게이지, 원 안은 투명. 값이 바뀔 때만 다시 그린다.
        /// 게이지는 아래에서 위로 찬다. 마나를 쓰는 유닛은 오른쪽 반이 체력(빨강), 왼쪽 반이 마나(파랑, 소켓에 끼워 예약된 만큼은 옅은 색).
        /// 마나를 쓰지 않는 유닛(적)은 고리 전체가 체력이다.
        /// </summary>
        Texture2D Ring(BattleUnit u)
        {
            float hp = Mathf.Clamp01(u.Hp / Mathf.Max(1f, u.Def.MaxHp));
            bool mana = u.UsesMana && u.Def.MaxMana > 0f;
            float mp = mana ? Mathf.Clamp01(u.Mana / u.Def.MaxMana) : 0f;
            float free = mana ? Mathf.Clamp01(u.FreeMana / u.Def.MaxMana) : 0f;
            int key = Mathf.RoundToInt(hp * 255f) | (Mathf.RoundToInt(mp * 255f) << 8) | (Mathf.RoundToInt(free * 255f) << 16) | ((mana ? 1 : 0) << 24);
            if (ringTex == null)
            {
                ringTex = new Texture2D(RingN, RingN, TextureFormat.RGBA32, false);
                ringTex.filterMode = FilterMode.Bilinear;
                ringTex.wrapMode = TextureWrapMode.Clamp;
                ringPx = new Color32[RingN * RingN];
                ringKey = -1;
            }
            if (key == ringKey) return ringTex;
            ringKey = key;

            Color32 outside = PanelColor, clear = new Color32(0, 0, 0, 0), rim = new Color32(20, 16, 14, 255);
            Color32 hpCol = new Color32(214, 52, 48, 255), emptyCol = new Color32(52, 44, 44, 255);
            Color32 manaCol = new Color32(52, 112, 236, 255), reservedCol = new Color32(128, 158, 204, 255);
            float mid = (RingN - 1) / 2f;
            for (int y = 0; y < RingN; y++)
                for (int x = 0; x < RingN; x++)
                {
                    float dx = (x - mid) / mid, dy = (y - mid) / mid;
                    float d = Mathf.Sqrt(dx * dx + dy * dy);
                    Color32 col;
                    if (d > 1f) col = outside;
                    else if (d < RingInner) col = clear;
                    else if (d > 0.96f || d < RingInner + 0.035f) col = rim;
                    else
                    {
                        float a = Mathf.Acos(Mathf.Clamp(-dy / d, -1f, 1f)) / Mathf.PI;      // 아래 0, 위 1
                        if (mana && dx < 0f) col = a <= free ? manaCol : a <= mp ? reservedCol : emptyCol;
                        else col = a <= hp ? hpCol : emptyCol;
                    }
                    ringPx[y * RingN + x] = col;
                }
            ringTex.SetPixels32(ringPx);
            ringTex.Apply(false);
            return ringTex;
        }
    }
}
