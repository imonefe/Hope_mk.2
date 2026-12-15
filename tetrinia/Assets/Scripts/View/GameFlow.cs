using UnityEngine;
using Tetrinia.Village;

namespace Tetrinia.View
{
    /// <summary>
    /// 게임 전체 흐름. 시작 화면 → 마을 맵. 전투도 따로 화면 없이 맵 위에서 벌어진다.
    /// 시간은 플레이어가 정한 배속(Speed)으로만 흐른다 (0 = 멈춤). 전투의 두루마리를 열어도 시간은 멈추지 않는다.
    /// </summary>
    public class GameFlow : MonoBehaviour
    {
        public World World { get; private set; }

        /// <summary>시간 배속: 0 멈춤, 1·2·3배 (개발자는 5·10배도). 전투도 이 배속을 그대로 따른다.</summary>
        public int Speed = 1;
        public const int MaxSpeed = 3;

        /// <summary>고를 수 있는 배속. 5·10배는 개발자 전용(에디터나 Development Build에서만 보인다).</summary>
        public static readonly int[] Speeds = { 0, 1, 2, 3, 5, 10 };
        public static bool DevMode { get { return Application.isEditor || Debug.isDebugBuild; } }
        public static int SpeedCount { get { return DevMode ? Speeds.Length : MaxSpeed + 1; } }

        /// <summary>맵 화면의 카메라 상태.</summary>
        public float MapCamX, MapCamY, MapCamSize = Ui.HalfHeight;

        /// <summary>지형 수정 모드: 땅을 파 칸을 확보하거나(TerrainTool = -1), 시설을 짓는다(TerrainTool = FacilityType 번호).</summary>
        public bool TerrainMode;
        public int TerrainTool = -1;

        /// <summary>길드에서 토벌 의뢰를 눌러 켜는 토벌 모드. 켜져 있는 동안 괴물이 남은 칸을 클릭해 토벌대를 보낼 수 있다.</summary>
        public bool HuntMode;

        /// <summary>유적 레이어를 보고 있는지. 레이어를 여는 동안 기지 카메라는 BaseCam에 맡겨 둔다.</summary>
        public bool RuinView;
        public float BaseCamX, BaseCamY, BaseCamSize = Ui.HalfHeight;

        GameObject current;
        int savedDay;          // 자동 저장을 마친 날

        void Start()
        {
            GameSettings.Load();
            GameSettings.Apply();
            ShowTitle();
        }

        public void ShowTitle()
        {
            World = null;
            Replace("Title");
            current.AddComponent<TitleController>().Flow = this;
        }

        public void NewGame()
        {
            Begin(new World(System.Environment.TickCount & 0xFFFF));
        }

        /// <summary>실험용 맵: 주민 10명, 시설 전부, 지하 일부와 유적 입구 2개가 갖춰진 마을에서 시작한다.</summary>
        public void NewSandbox()
        {
            Begin(World.CreateSandbox(System.Environment.TickCount & 0xFFFF));
        }

        /// <summary>저장 파일에서 이어 한다. 실패하면 false.</summary>
        public bool ContinueGame()
        {
            World loaded;
            try { loaded = SaveSystem.Load(); }
            catch (System.Exception e) { Debug.LogWarning("불러오기 실패: " + e.Message); return false; }
            if (loaded == null) return false;
            Begin(loaded);
            return true;
        }

        void Begin(World world)
        {
            World = world;
            savedDay = world.Day;
            Speed = GameSettings.StartPaused ? 0 : 1;
            MapCamX = 0f; MapCamY = 0f; MapCamSize = Ui.HalfHeight;
            TerrainMode = false; TerrainTool = -1; HuntMode = false;
            RuinView = false;
            ShowMap();
        }

        /// <summary>지금 저장한다. 되면 null, 아니면 이유.</summary>
        public string SaveNow()
        {
            if (World == null) return "저장할 게임이 없습니다";
            string why = World.CheckSave();
            if (why != null) return why;
            try { SaveSystem.Save(World); }
            catch (System.Exception e) { return "저장하지 못했습니다: " + e.Message; }
            savedDay = World.Day;
            return null;
        }

        void Update()
        {
            if (World == null) return;
            float dt = Mathf.Min(Time.deltaTime, 0.05f);
            for (int i = 0; i < Speed; i++) World.Update(dt);

            // 자동 저장: 새벽 문구를 고른 뒤, 적과 전투가 없을 때 하루 한 번
            if (GameSettings.AutoSave && World.Day != savedDay && !World.AwaitingOmen && World.CheckSave() == null)
            {
                if (SaveNow() == null) World.Notices.Add(World.Day + "일차 아침, 자동 저장했습니다.");
            }
        }

        public void ShowMap()
        {
            Replace("Map");
            current.AddComponent<MapController>().Flow = this;
        }

        void Replace(string name)
        {
            if (current != null) Destroy(current);
            Time.timeScale = 1f;
            current = new GameObject(name);
            current.transform.SetParent(transform, false);
        }
    }

    /// <summary>Play를 누르면 게임을 자동으로 띄운다. 씬에 아무것도 배치할 필요가 없다.</summary>
    public static class PrototypeBootstrap
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Launch()
        {
            if (Object.FindFirstObjectByType<GameFlow>() != null) return;
            new GameObject("Tetrinia").AddComponent<GameFlow>();
        }
    }
}
