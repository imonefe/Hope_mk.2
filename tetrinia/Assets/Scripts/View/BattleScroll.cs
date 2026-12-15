using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using Tetrinia.Battle;
using Tetrinia.Village;

namespace Tetrinia.View
{
    /// <summary>
    /// 맵 위 전투의 두루마리. 전투 중인 유닛을 클릭하면 화면 아래에 그 유닛의 손패와 소켓이 펼쳐진다.
    /// 아군은 초상화가 왼쪽 아래, 적은 좌우를 뒤집어 초상화가 오른쪽 아래에 오고 소켓도 오른쪽에서 왼쪽으로 흐른다.
    /// 두루마리를 열어도 시간은 멈추지 않는다 (일시정지·배속은 플레이어가 직접 쓴다).
    /// 계시(G)를 내린 아군만 직접 조작할 수 있다: 손패를 소켓으로 끌어다 놓기, 클릭하면 가장 앞 빈칸에 놓기,
    /// 소켓의 타일을 클릭하면 손으로 되돌리기, 이동 타일 오른쪽 클릭은 쓰임새 바꾸기(앞·뒤·앞 점프·뒤 점프).
    /// 소켓 0은 다음 박자에 시작하는 칸이고, 실행 중인 여러 칸짜리 타일이 잠근 칸에는 놓을 수 없다.
    /// </summary>
    public class BattleScroll
    {
        // 화면 고정 좌표 (화면 가운데가 0, 세로 22.5칸). 아군 기준이며 적은 x를 뒤집는다
        const float BodyX = 1.6f, BodyY = -8.55f, BodyW = 33.6f, BodyH = 4.3f;
        const float PortraitX = -17.6f, PortraitY = -8.4f, PortraitW = 4.4f, PortraitH = 4.6f;
        const float TitleY = -5.85f, TitleH = 0.8f;
        const float HandX0 = -14.0f, HandY = -7.35f, HandW = 2.3f, HandH = 1.55f, HandPitch = 2.42f, Separator = 0.45f;
        const float NowX = -13.6f, SockX0 = -10.6f, SockPitch = 2.95f, SockW = 2.8f, SockH = 1.55f, SockY = -9.6f;

        static readonly Color Paper = new Color(0.87f, 0.79f, 0.62f, 0.97f);
        static readonly Color Wood = new Color(0.36f, 0.24f, 0.16f, 1f);
        static readonly Color Ink = new Color(0.18f, 0.12f, 0.08f, 1f);
        static readonly Color Empty = new Color(0.62f, 0.54f, 0.40f, 1f);
        static readonly Color Locked = new Color(0.35f, 0.30f, 0.24f, 1f);
        static readonly Color RevelationColor = new Color(0.35f, 0.95f, 1f, 1f);

        public Encounter Fight { get; private set; }
        public BattleUnit Unit { get; private set; }
        public bool IsOpen { get { return Unit != null; } }

        /// <summary>맵에 띄울 짧은 알림 (MapController가 가져가서 비운다).</summary>
        public string Notice;

        /// <summary>초상화 그리기 (MapController가 넣어 준다): 칸, 교전, 유닛.</summary>
        public Action<Rect, Encounter, BattleUnit> DrawPortrait;

        BattleTile dragTile;
        Vector2 dragOffset;
        bool dragMoved;
        Vector2 pressGui;
        bool dragFromSocket;

        float Mirror { get { return Unit != null && !Unit.IsAlly ? -1f : 1f; } }

        public void Open(Encounter e, BattleUnit u)
        {
            Fight = e; Unit = u;
            dragTile = null;
        }

        public void Close()
        {
            Fight = null; Unit = null; dragTile = null;
        }

        /// <summary>교전이 끝났거나 유닛이 쓰러졌으면 닫는다.</summary>
        public void Validate()
        {
            if (Unit == null) return;
            if (Fight == null || Fight.Finished || Unit.Dead) Close();
        }

        // ───────── 자리 ─────────

        Rect R(float x, float y, float w, float h) { return Ui.HudRect(x * Mirror, y, w, h); }

        Rect BodyRect() { return R(BodyX, BodyY, BodyW, BodyH); }
        Rect PortraitRect() { return R(PortraitX, PortraitY, PortraitW, PortraitH); }
        Rect TitleRect() { return Ui.HudRect(0f, TitleY, 39.6f, TitleH); }
        Rect RevelationButton() { return Ui.HudRect(11.6f, TitleY, 6.4f, 0.72f); }
        Rect CloseButton() { return Ui.HudRect(17.6f, TitleY, 4.0f, 0.72f); }
        Rect NowRect() { return R(NowX, SockY, 2.4f, SockH); }
        Rect SocketRect(int i) { return R(SockX0 + i * SockPitch, SockY, SockW, SockH); }

        /// <summary>소켓 s부터 cost칸을 덮는 자리.</summary>
        Rect SpanRect(int s, int cost)
        {
            float x0 = SockX0 + s * SockPitch, x1 = SockX0 + (s + cost - 1) * SockPitch;
            return R((x0 + x1) / 2f, SockY, x1 - x0 + SockW, SockH);
        }

        /// <summary>손패(소켓에 놓이지 않은 타일)와 각 타일의 자리. 이동 타일이 앞에 오고 얇은 칸막이가 뒤따른다.</summary>
        List<KeyValuePair<BattleTile, Rect>> HandLayout()
        {
            var list = new List<KeyValuePair<BattleTile, Rect>>();
            float x = HandX0;
            bool sawMove = false, separated = false;
            for (int i = 0; i < Unit.Hand.Count; i++)
            {
                var t = Unit.Hand[i];
                if (t.Placed) continue;
                if (t.IsMove) sawMove = true;
                else if (sawMove && !separated) { x += Separator; separated = true; }
                list.Add(new KeyValuePair<BattleTile, Rect>(t, R(x, HandY, HandW, HandH)));
                x += HandPitch;
            }
            return list;
        }

        /// <summary>마우스가 두루마리 위에 있는지 (그 클릭은 맵으로 가지 않는다).</summary>
        public bool Contains(Vector2 gui)
        {
            if (!IsOpen) return false;
            return BodyRect().Contains(gui) || PortraitRect().Contains(gui) || TitleRect().Contains(gui);
        }

        bool CanEdit { get { return Unit != null && Unit.IsAlly && Unit.PlayerControlled && !Unit.Dead; } }

        // ───────── 입력 ─────────

        /// <summary>두루마리의 입력. 입력을 썼으면 true (맵은 이 프레임의 클릭을 무시한다).</summary>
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

            // 끌고 있는 타일
            if (dragTile != null)
            {
                if ((gui - pressGui).magnitude > 6f) dragMoved = true;
                if (mouse.leftButton.wasReleasedThisFrame) { Drop(gui); }
                return true;
            }

            bool inside = Contains(gui);
            if (mouse.rightButton.wasPressedThisFrame && inside)
            {
                var t = TileUnder(gui);
                if (t != null && t.IsMove)
                {
                    if (CanEdit) Unit.CycleMove(t);
                    else Notice = EditHint();
                }
                return true;
            }
            if (!mouse.leftButton.wasPressedThisFrame) return inside;
            if (!inside) return false;

            if (CloseButton().Contains(gui)) { Close(); return true; }
            if (Unit.IsAlly && RevelationButton().Contains(gui)) { ToggleRevelation(); return true; }

            var tile = TileUnder(gui);
            if (tile == null) return true;
            if (!CanEdit) { Notice = EditHint(); return true; }
            if (tile == Unit.Current) { Notice = "실행 중인 타일은 끝날 때까지 바꿀 수 없습니다"; return true; }

            dragTile = tile;
            dragFromSocket = tile.Placed;
            dragMoved = false;
            pressGui = gui;
            Rect from = tile.Placed ? SpanRect(tile.Socket, tile.Def.Cost) : RectOfHand(tile);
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

        void Drop(Vector2 gui)
        {
            var t = dragTile;
            dragTile = null;
            if (t == null || !Unit.Hand.Contains(t)) return;
            if (!dragMoved)
            {
                // 그냥 클릭: 손패의 타일은 가장 앞 빈칸으로, 소켓의 타일은 손으로 (집을 때 이미 빠졌다)
                if (!dragFromSocket)
                {
                    int s = Unit.FirstFit(t);
                    if (s >= 0) Unit.Place(t, s);
                    else Notice = "남은 소켓이 없습니다";
                }
                return;
            }
            int socket = SocketUnder(gui + dragOffset);
            if (socket < 0) return;                       // 소켓 밖에 놓으면 손으로 돌아간다
            // 여러 칸짜리는 놓은 칸이 첫 칸이 되도록, 안 맞으면 앞쪽으로 당겨서 맞춰 본다
            for (int s = socket; s >= Math.Max(0, socket - t.Def.Cost + 1); s--)
                if (Unit.Place(t, s)) return;
            Notice = "그 자리에는 놓을 수 없습니다";
        }

        int SocketUnder(Vector2 gui)
        {
            for (int i = 0; i < BattleConfig.Sockets; i++)
            {
                var r = SocketRect(i);
                r.xMin -= (SockPitch - SockW) * Ui.PixelsPerUnitHud / 2f;
                r.xMax += (SockPitch - SockW) * Ui.PixelsPerUnitHud / 2f;
                r.yMin -= r.height * 0.6f; r.yMax += r.height * 0.6f;
                if (r.Contains(gui)) return i;
            }
            return -1;
        }

        Rect RectOfHand(BattleTile t)
        {
            foreach (var kv in HandLayout()) if (kv.Key == t) return kv.Value;
            return new Rect();
        }

        BattleTile TileUnder(Vector2 gui)
        {
            foreach (var kv in HandLayout()) if (kv.Value.Contains(gui)) return kv.Key;
            for (int i = 0; i < BattleConfig.Sockets; i++)
            {
                var t = Unit.TileAt(i);
                if (t == null) continue;
                int start = t == Unit.Current ? 0 : t.Socket;
                int cost = t == Unit.Current ? Unit.Busy : t.Def.Cost;
                if (SpanRect(start, Math.Max(1, cost)).Contains(gui)) return t;
            }
            return null;
        }

        // ───────── 그리기 (OnGUI 안에서) ─────────

        public void Draw(World world)
        {
            if (!IsOpen) return;
            var u = Unit;

            // 제목 줄: 이름, 체력, 상태, 월드 턴 안내, 버튼
            Ui.Fill(TitleRect(), new Color(0.08f, 0.06f, 0.05f, 0.88f));
            string side = u.IsAlly ? "<color=#88DD99>아군</color>" : "<color=#FF8866>적</color>";
            string state = u.IsAlly ? (u.PlayerControlled ? "  <color=#66F2FF><b>계시 중</b></color>" : "  <color=#BBBBBB>AI가 조종</color>") : "  <color=#BBBBBB>적의 계획 (보기만)</color>";
            if (u.Guarding) state += "  <color=#9FC0FF>방어 중</color>";
            string beat = "  ·  다음 손패까지 " + (BattleConfig.Sockets - world.CombatBeats % BattleConfig.Sockets) + "박자";
            var tr = TitleRect();
            GUI.Label(new Rect(tr.x + 8f, tr.y, tr.width * 0.6f, tr.height),
                side + "  <b>" + u.Def.Name + "</b>   체력 " + Mathf.CeilToInt(u.Hp) + "/" + Mathf.RoundToInt(u.Def.MaxHp) + state + beat, Ui.Label);
            if (u.IsAlly) Ui.Button(RevelationButton(), u.PlayerControlled ? "계시 거두기 (G)" : "계시 내리기 (G)", u.PlayerControlled ? new Color(0.15f, 0.5f, 0.6f, 0.95f) : new Color(0.25f, 0.25f, 0.3f, 0.95f));
            Ui.Button(CloseButton(), "닫기 (Esc)", new Color(0.25f, 0.25f, 0.28f, 0.95f));

            // 두루마리 몸통과 양 끝의 나무 막대
            var body = BodyRect();
            Ui.Fill(body, Paper);
            Ui.Fill(new Rect(body.x, body.y, body.width, body.height * 0.08f), Wood);
            Ui.Fill(new Rect(body.x, body.yMax - body.height * 0.08f, body.width, body.height * 0.08f), Wood);
            if (u.PlayerControlled)
            {
                var c = RevelationColor; c.a = 0.35f + 0.25f * Mathf.Sin(Time.unscaledTime * 4f);
                Ui.Fill(new Rect(body.x, body.y, 4f, body.height), c);
                Ui.Fill(new Rect(body.xMax - 4f, body.y, 4f, body.height), c);
            }

            // 초상화
            var pr = PortraitRect();
            Ui.Fill(new Rect(pr.x - 3f, pr.y - 3f, pr.width + 6f, pr.height + 6f), u.PlayerControlled ? RevelationColor : Wood);
            if (DrawPortrait != null) DrawPortrait(pr, Fight, u);

            // 지금 실행 중인 타일과 진행 정도
            var now = NowRect();
            Ui.Fill(now, Locked);
            if (u.Current != null)
            {
                DrawTile(now, u.Current, 1f);
                Ui.Fill(new Rect(now.x, now.yMax - 5f, now.width * u.CurrentProgress, 5f), new Color(1f, 0.9f, 0.4f, 1f));
            }
            GUI.Label(new Rect(now.x, now.y - now.height * 0.55f, now.width, now.height * 0.5f), "<color=#3A2A1A>지금</color>", Ui.Small);

            // 소켓 (0 = 다음 박자)
            for (int i = 0; i < BattleConfig.Sockets; i++)
            {
                var r = SocketRect(i);
                Ui.Fill(r, i < u.Busy ? Locked : Empty);
                GUI.Label(new Rect(r.x, r.y - r.height * 0.55f, r.width, r.height * 0.5f), "<color=#3A2A1A>" + (i + 1) + "</color>", Ui.Small);
            }
            if (u.Busy > 0 && u.Current != null)
            {
                var span = SpanRect(0, u.Busy);
                DrawTile(span, u.Current, 0.55f);
                GUI.Label(span, "<color=#FFFFFF>실행 중</color>", Ui.Small);
            }
            for (int i = 0; i < u.Hand.Count; i++)
            {
                var t = u.Hand[i];
                if (!t.Placed || t == dragTile) continue;
                DrawTile(SpanRect(t.Socket, t.Def.Cost), t, 1f);
            }
            // 박자 진행: 소켓 줄 위에 얇은 막대
            var first = SocketRect(0);
            float frac = Mathf.Clamp01(world.CombatClock / BattleConfig.SocketSeconds);
            Ui.Fill(new Rect(first.x, first.yMax + 2f, first.width * frac, 3f), new Color(0.9f, 0.5f, 0.2f, 0.9f));

            // 손패
            foreach (var kv in HandLayout())
            {
                if (kv.Key == dragTile) continue;
                DrawTile(kv.Value, kv.Key, CanEdit ? 1f : 0.75f);
            }

            // 끌고 있는 타일은 마우스를 따라간다
            Vector2 gui, wp;
            if (dragTile != null && Ui.MousePosition(out gui, out wp))
            {
                float w = HandW * Ui.PixelsPerUnitHud * (dragTile.Def.Cost > 1 ? (dragTile.Def.Cost * SockPitch - (SockPitch - SockW)) / HandW : 1f);
                float h = HandH * Ui.PixelsPerUnitHud;
                var c = gui + dragOffset;
                DrawTile(new Rect(c.x - w / 2f, c.y - h / 2f, w, h), dragTile, 1f);
            }
        }

        void DrawTile(Rect r, BattleTile t, float bright)
        {
            var c = new Color(t.Def.R * bright, t.Def.G * bright, t.Def.B * bright, 1f);
            Ui.Fill(r, Ink);
            Ui.Fill(new Rect(r.x + 2f, r.y + 2f, r.width - 4f, r.height - 4f), c);
            string label = t.Def.Name;
            if (t.IsMove) label = MoveLabel(t);
            if (t.Def.Cost > 1) label += " <color=#5A4030>" + t.Def.Cost + "초</color>";
            GUI.Label(r, "<color=#20140C>" + label + "</color>", Ui.Small);
        }

        /// <summary>이동 타일의 쓰임새를 화면 방향 화살표로. 앞(상대 진영 쪽)이 화면의 어느 쪽인지는 교전마다 다르다.</summary>
        string MoveLabel(BattleTile t)
        {
            int forwardOnScreen = (Unit.IsAlly ? 1 : -1) * (Fight != null ? Fight.EnemySide : 1);
            int dir = t.IsForward ? forwardOnScreen : -forwardOnScreen;
            if (t.IsJump) return dir > 0 ? "점프 ↗" : "↖ 점프";
            return dir > 0 ? "이동 →" : "← 이동";
        }
    }
}
