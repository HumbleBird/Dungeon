using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;

namespace DungeonDice
{
    /// <summary>
    /// 저장 파일 읽기/쓰기. 임시 파일에 다 쓴 뒤 바꿔치기하고, 직전 저장은 .bak으로 남긴다
    /// (쓰는 도중 꺼져도 옛 저장이나 새 저장 중 하나는 온전하다).
    /// 읽을 때 본 파일이 깨졌으면 .bak으로 되살리고, 깨진 파일은 .bad로 남겨 둔다.
    /// </summary>
    public static class SafeFile
    {
        static string Bak(string path) => path + ".bak";
        static string Tmp(string path) => path + ".tmp";
        static string Bad(string path) => path + ".bad";

        public static bool Exists(string path) => File.Exists(path) || File.Exists(Bak(path));

        public static void Write(string path, string text)
        {
            string tmp = Tmp(path);
            var bytes = new UTF8Encoding(false).GetBytes(text);
            using (var f = new FileStream(tmp, FileMode.Create, FileAccess.Write))
            {
                f.Write(bytes, 0, bytes.Length);
                f.Flush(true);   // 디스크까지 내려보낸 뒤에 바꿔치기한다
            }
            if (!File.Exists(path)) { File.Move(tmp, path); return; }
            try { File.Replace(tmp, path, Bak(path)); }
            catch (Exception)
            {
                // Replace를 못 쓰는 저장소: 이름 바꾸기 두 번 (그 사이에 꺼지면 .bak에서 되살린다)
                if (File.Exists(path)) { File.Delete(Bak(path)); File.Move(path, Bak(path)); }
                File.Move(tmp, path);
            }
        }

        /// <summary>JSON 파일을 읽는다. 읽을 수 없으면 null이고, 파일은 있는데 못 읽은 것이면 broken = true.</summary>
        public static T Read<T>(string path, Predicate<T> valid, out bool broken) where T : class
        {
            broken = false;
            foreach (var p in new[] { path, Bak(path) })
            {
                if (!File.Exists(p)) continue;
                try
                {
                    var v = JsonUtility.FromJson<T>(File.ReadAllText(p));
                    if (v != null && valid(v))
                    {
                        if (p != path) Recover(path);
                        broken = false;
                        return v;
                    }
                    Debug.LogWarning("[DungeonDice] 저장 파일의 내용이 비었거나 잘못되었습니다: " + Path.GetFileName(p));
                }
                catch (IOException e)
                {
                    // 다른 프로그램이 잡고 있는 등 잠깐 못 읽는 것일 수 있다: 옛 저장으로 되돌리지 않는다
                    Debug.LogWarning($"[DungeonDice] 저장 파일을 열지 못했습니다 ({Path.GetFileName(p)}): {e.Message}");
                    broken = true;
                    return null;
                }
                catch (Exception e) { Debug.LogWarning($"[DungeonDice] 저장 파일이 깨졌습니다 ({Path.GetFileName(p)}): {e.Message}"); }
                broken = true;
            }
            if (broken) KeepBad(path);
            return null;
        }

        static void Recover(string path)
        {
            KeepBad(path);
            try { File.Copy(Bak(path), path, true); Debug.LogWarning("[DungeonDice] 직전 저장으로 되살렸습니다: " + Path.GetFileName(path)); }
            catch (Exception e) { Debug.LogWarning("[DungeonDice] 직전 저장으로 되살리지 못했습니다: " + e.Message); }
        }

        /// <summary>깨진 파일은 다음 저장이 덮어써도 남도록 따로 둔다.</summary>
        static void KeepBad(string path)
        {
            try { if (File.Exists(path)) File.Copy(path, Bad(path), true); }
            catch (Exception e) { Debug.LogWarning("[DungeonDice] 깨진 저장을 따로 두지 못했습니다: " + e.Message); }
        }

        /// <summary>파일과 그 사본을 모두 지운다 (사본이 남으면 지운 저장이 되살아난다).</summary>
        public static void Delete(string path)
        {
            foreach (var p in new[] { path, Bak(path), Tmp(path), Bad(path) })
                if (File.Exists(p)) File.Delete(p);
        }
    }

    /// <summary>저장을 다른 진행으로 바꾸기 전에 남겨 두는 사본 (persistentDataPath/backup, 최근 5벌).</summary>
    public static class SaveBackup
    {
        const int Keep = 5;
        static string Root => Path.Combine(Application.persistentDataPath, "backup");

        /// <summary>새 백업 폴더를 만들고 오래된 것을 지운다.</summary>
        public static string NewFolder(string tag)
        {
            string dir = Path.Combine(Root, DateTime.Now.ToString("yyyyMMdd_HHmmss_fff") + "_" + tag);
            Directory.CreateDirectory(dir);
            var all = new List<string>(Directory.GetDirectories(Root));
            all.Sort(StringComparer.Ordinal);   // 이름이 시각이라 오래된 순
            for (int i = 0; i < all.Count - Keep; i++)
                try { Directory.Delete(all[i], true); } catch (Exception e) { Debug.LogWarning("[DungeonDice] 오래된 백업을 지우지 못했습니다: " + e.Message); }
            return dir;
        }

        public static void DeleteAll() { if (Directory.Exists(Root)) Directory.Delete(Root, true); }
    }
}
