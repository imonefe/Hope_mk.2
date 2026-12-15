using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;
using Tetrinia.View;

namespace Tetrinia.EditorTools
{
    /// <summary>
    /// 메뉴 Tetrinia > Art. 프로젝트 폴더의 ArtRaw(ChatGPT 원본, 유니티가 읽지 않는 곳)에서 그림을 읽어
    /// 진짜 도트로 정리한 뒤 Assets/Resources/Art/&lt;분류&gt;/에 PNG로 쓴다. 원본은 읽기만 하고 절대 고치지 않는다.
    /// </summary>
    public static class ArtPipeline
    {
        public const string RawFolderName = "ArtRaw";
        public const string ReportFileName = "ArtReport.md";

        public class Row
        {
            public string Id, Label, Source = "", Block = "", Size = "", Colors = "", Status = "", Memo = "";
            public bool Redo, Ok;
        }

        public static string ProjectRoot { get { return Path.GetDirectoryName(Application.dataPath); } }
        public static string RawFolder { get { return Path.Combine(ProjectRoot, RawFolderName); } }
        /// <summary>모든 그림이 같이 쓰는 팔레트. 이 그림에 들어 있는 불투명한 색들이 팔레트가 된다 (칸 크기는 상관없음).</summary>
        public static string PaletteFile { get { return Path.Combine(ProjectRoot, "ArtRef", "palette.png"); } }

        /// <summary>팔레트 그림을 읽는다. 없으면 null (그러면 색을 맞추지 않는다).</summary>
        public static Rgba[] LoadPalette()
        {
            if (!File.Exists(PaletteFile)) return null;
            var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            try
            {
                if (!tex.LoadImage(File.ReadAllBytes(PaletteFile))) return null;
                var seen = new HashSet<int>();
                var list = new List<Rgba>();
                foreach (var c in tex.GetPixels32())
                {
                    if (c.a < 128) continue;
                    int key = c.r << 16 | c.g << 8 | c.b;
                    if (seen.Add(key)) list.Add(new Rgba(c.r, c.g, c.b, 255));
                }
                return list.Count > 0 ? list.ToArray() : null;
            }
            finally { UnityEngine.Object.DestroyImmediate(tex); }
        }

        [MenuItem("Tetrinia/Art/Process Raw (바뀐 것만)", false, 1)]
        static void ProcessChanged() { Run(false); }

        [MenuItem("Tetrinia/Art/Process Raw (모두 다시)", false, 2)]
        static void ProcessAll() { Run(true); }

        [MenuItem("Tetrinia/Art/ArtRaw 폴더 열기", false, 20)]
        static void OpenRaw()
        {
            Directory.CreateDirectory(RawFolder);
            EditorUtility.RevealInFinder(RawFolder + Path.DirectorySeparatorChar);
        }

        [MenuItem("Tetrinia/Art/마지막 결과 보기", false, 21)]
        static void ShowLast() { ArtReportWindow.Open(null); }

        static void Run(bool all)
        {
            Directory.CreateDirectory(RawFolder);

            // ArtRaw 안의 그림 파일 (하위 폴더 포함). 이름은 대소문자를 가리지 않는다.
            var raws = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var f in Directory.GetFiles(RawFolder, "*.*", SearchOption.AllDirectories))
            {
                string ext = Path.GetExtension(f).ToLowerInvariant();
                if (ext != ".png" && ext != ".jpg" && ext != ".jpeg") continue;
                raws[Path.GetFileNameWithoutExtension(f)] = f;
            }

            var palette = LoadPalette();
            if (palette == null) Debug.LogWarning("ArtRef/palette.png가 없어 공용 팔레트로 색을 맞추지 않습니다.");
            DateTime paletteTime = palette != null ? File.GetLastWriteTimeUtc(PaletteFile) : DateTime.MinValue;

            var rows = new List<Row>();
            bool wrote = false;
            try
            {
                for (int i = 0; i < ArtSpecs.All.Length; i++)
                {
                    var spec = ArtSpecs.All[i];
                    EditorUtility.DisplayProgressBar("도트 정리", spec.Id, (float)i / ArtSpecs.All.Length);
                    var row = new Row { Id = spec.Id, Label = spec.Label };
                    rows.Add(row);

                    string outAsset = ArtImportSettings.ArtFolder + ArtLibrary.Folder(spec.Id) + "/" + spec.Id + ".png";
                    string outFile = Path.Combine(ProjectRoot, outAsset);
                    string raw;
                    if (!raws.TryGetValue(spec.Id, out raw))
                    {
                        row.Status = File.Exists(outFile) ? "원본 없음 (예전 결과 사용)" : "원본 없음 (박스로 그림)";
                        continue;
                    }
                    raws.Remove(spec.Id);
                    if (!all && File.Exists(outFile) && File.GetLastWriteTimeUtc(outFile) >= File.GetLastWriteTimeUtc(raw)
                        && File.GetLastWriteTimeUtc(outFile) >= paletteTime)     // 팔레트가 바뀌면 모두 다시 맞춘다
                    {
                        row.Status = "바뀐 것 없음 (건너뜀)";
                        row.Ok = true;
                        continue;
                    }

                    var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                    try
                    {
                        if (!tex.LoadImage(File.ReadAllBytes(raw)))
                        {
                            row.Status = "읽을 수 없는 파일"; row.Redo = true;
                            continue;
                        }
                        var c32 = tex.GetPixels32();
                        var src = new Rgba[c32.Length];
                        for (int k = 0; k < c32.Length; k++) src[k] = new Rgba(c32[k].r, c32[k].g, c32[k].b, c32[k].a);
                        var res = PixelArtProcessor.Process(src, tex.width, tex.height, spec, palette);
                        Fill(row, res);
                        // 다시 뽑아야 하는 결과는 저장하지 않는다 (예전 그림이나 박스가 그대로 쓰인다)
                        if (res.NeedsRedo) row.Status += " (저장 안 함)";
                        else { Save(res, outFile); wrote = true; }
                    }
                    catch (Exception e)
                    {
                        row.Status = "오류: " + e.Message; row.Redo = true;
                        Debug.LogException(e);
                    }
                    finally { UnityEngine.Object.DestroyImmediate(tex); }
                }
            }
            finally { EditorUtility.ClearProgressBar(); }

            foreach (var kv in raws)
                rows.Add(new Row { Id = Path.GetFileName(kv.Value), Label = "", Status = "목록에 없는 이름 (무시함)" });

            if (wrote) AssetDatabase.Refresh();
            WriteReport(rows);
            ArtReportWindow.Open(rows);

            int done = 0, redo = 0;
            foreach (var r in rows) { if (r.Redo) redo++; else if (r.Ok) done++; }
            Debug.Log("[도트 정리] 완료 " + done + "개, 다시 뽑기 필요 " + redo + "개. 자세한 표: " + ReportFileName);
        }

        static void Save(ArtResult res, string outFile)
        {
            var tex = new Texture2D(res.OutW, res.OutH, TextureFormat.RGBA32, false);
            var px = new Color32[res.Pixels.Length];
            for (int i = 0; i < px.Length; i++) { var p = res.Pixels[i]; px[i] = new Color32(p.R, p.G, p.B, p.A); }
            tex.SetPixels32(px);
            tex.Apply(false);
            Directory.CreateDirectory(Path.GetDirectoryName(outFile));
            File.WriteAllBytes(outFile, tex.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(tex);
        }

        static void Fill(Row row, ArtResult res)
        {
            row.Source = res.SrcW + "×" + res.SrcH;
            row.Block = res.BlockX <= 0f ? "못 찾음"
                      : Mathf.Abs(res.BlockX - res.BlockY) < 0.05f ? res.BlockX.ToString("0.0")
                      : res.BlockX.ToString("0.0") + "×" + res.BlockY.ToString("0.0");
            row.Size = res.ContentW + "×" + res.ContentH + " → " + res.OutW + "×" + res.OutH;
            row.Colors = res.Colors.ToString();
            row.Redo = res.NeedsRedo;
            row.Ok = !res.NeedsRedo;
            row.Status = res.NeedsRedo ? "다시 뽑기 필요" : "완료";
            var memo = new List<string>(res.Problems);
            memo.AddRange(res.Notes);
            row.Memo = string.Join(", ", memo.ToArray());
        }

        static void WriteReport(List<Row> rows)
        {
            var sb = new StringBuilder();
            sb.AppendLine("# 도트 정리 결과 (" + DateTime.Now.ToString("yyyy-MM-dd HH:mm") + ")");
            sb.AppendLine();
            sb.AppendLine("| 파일 이름 | 대상 | 원본 크기 | 덩어리 크기 | 내용 → 최종 | 색 수 | 상태 | 메모 |");
            sb.AppendLine("| --- | --- | --- | --- | --- | --- | --- | --- |");
            foreach (var r in rows)
                sb.AppendLine("| " + r.Id + " | " + r.Label + " | " + r.Source + " | " + r.Block + " | " + r.Size + " | " + r.Colors
                    + " | " + (r.Redo ? "**" + r.Status + "**" : r.Status) + " | " + r.Memo + " |");
            File.WriteAllText(Path.Combine(ProjectRoot, ReportFileName), sb.ToString(), new UTF8Encoding(false));
        }
    }

    /// <summary>정리 결과 표를 보여 주는 창.</summary>
    public class ArtReportWindow : EditorWindow
    {
        List<ArtPipeline.Row> rows;
        Vector2 scroll;
        GUIStyle cell;

        public static void Open(List<ArtPipeline.Row> rows)
        {
            var w = GetWindow<ArtReportWindow>("도트 정리 결과");
            if (rows != null) w.rows = rows;
            w.minSize = new Vector2(980, 300);
            w.Repaint();
        }

        static readonly float[] Widths = { 170, 90, 85, 80, 115, 45, 170, 360 };
        static readonly string[] Heads = { "파일 이름", "대상", "원본 크기", "덩어리", "내용 → 최종", "색 수", "상태", "메모" };

        void OnGUI()
        {
            if (cell == null) { cell = new GUIStyle(EditorStyles.label); cell.richText = true; cell.wordWrap = true; }
            if (rows == null)
            {
                EditorGUILayout.HelpBox("아직 정리한 결과가 없습니다. 메뉴 Tetrinia > Art > Process Raw를 누르세요.\n"
                    + "원본 폴더: " + ArtPipeline.RawFolder, MessageType.Info);
                return;
            }
            EditorGUILayout.LabelField("원본: " + ArtPipeline.RawFolder + "     결과: Assets/Resources/Art     표 파일: " + ArtPipeline.ReportFileName);
            EditorGUILayout.BeginHorizontal();
            for (int i = 0; i < Heads.Length; i++) GUILayout.Label("<b>" + Heads[i] + "</b>", cell, GUILayout.Width(Widths[i]));
            EditorGUILayout.EndHorizontal();
            scroll = EditorGUILayout.BeginScrollView(scroll);
            foreach (var r in rows)
            {
                string status = r.Redo ? "<color=#FF6655><b>" + r.Status + "</b></color>"
                              : r.Ok ? "<color=#66CC77>" + r.Status + "</color>" : "<color=#999999>" + r.Status + "</color>";
                string[] v = { r.Id, r.Label, r.Source, r.Block, r.Size, r.Colors, status, r.Memo };
                EditorGUILayout.BeginHorizontal();
                for (int i = 0; i < v.Length; i++) GUILayout.Label(v[i], cell, GUILayout.Width(Widths[i]));
                EditorGUILayout.EndHorizontal();
            }
            EditorGUILayout.EndScrollView();
        }
    }
}
