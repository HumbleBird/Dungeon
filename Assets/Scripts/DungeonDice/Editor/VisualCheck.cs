using System.IO;
using UnityEditor;
using UnityEngine;

namespace DungeonDice.EditorTools
{
    /// <summary>
    /// 터미널에서 새 몬스터 모델이 제대로 나오는지 PNG로 확인한다 (Logs/vis). 
    /// Unity -batchmode -projectPath . -executeMethod DungeonDice.EditorTools.VisualCheck.Run (GPU 필요: -nographics 쓰지 말 것)
    /// 제네릭 클립(거미 · 지네 · 새끼 거미)은 동작 몇 지점을 샘플링해서 찍는다. 휴머노이드(좀비 보스)는 기본 자세만.
    /// </summary>
    public static class VisualCheck
    {
        static readonly (string name, string unit)[] Targets =
        {
            ("boss_spider", "boss_spider"), ("spiderling", "spiderling"), ("boss_centipede", "boss_centipede"),
            ("boss_zombie", "boss_zombie"), ("mimic", "mimic"), ("hall", "hall"),
        };

        public static void Run()
        {
            ArtRegistryBuilder.Build(true);
            Directory.CreateDirectory("Logs/vis");
            var _ = Database.Units.Count;
            var camGo = new GameObject("Cam"); var cam = camGo.AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = new Color(0.32f, 0.34f, 0.38f);
            var lightGo = new GameObject("Light"); var l = lightGo.AddComponent<Light>(); l.type = LightType.Directional; l.intensity = 1.4f;
            lightGo.transform.rotation = Quaternion.Euler(50, -30, 0);
            RenderSettings.ambientLight = new Color(0.55f, 0.55f, 0.6f);
            foreach (var (name, uid) in Targets)
            {
                var d = Database.Units[uid];
                var root = new GameObject(name);
                var body = new GameObject("Body").transform; body.SetParent(root.transform, false);
                var model = Art.SpawnModel(d.Model, body, d.Height, d.Footprint, Color.white);
                if (model == null) { Debug.LogWarning("[VisualCheck] 모델 없음: " + name + " (" + d.Model + ")"); Object.DestroyImmediate(root); continue; }
                var clips = Art.Clips(d.AnimSet);
                Debug.Log($"[VisualCheck] {name}: 모델 OK, 클립 {(clips == null ? "없음" : (clips.Idle != null ? clips.Idle.name : "-") + "/" + (clips.Move != null ? clips.Move.name : "-") + "/" + (clips.Attack != null ? clips.Attack.name : "-"))}");
                if (name == "mimic")
                {
                    var rig = MimicRig.Attach(model, body);
                    if (rig != null) rig.SendMessage("LateUpdate");
                    Shot(cam, root, name + "_open");
                }
                Shot(cam, root, name + "_rest");
                if (clips != null)
                    foreach (var (label, clip, f) in new (string, AnimationClip, float)[] { ("walk", clips.Move, 0.25f), ("walk2", clips.Move, 0.75f), ("attack", clips.Attack, 0.45f), ("death", clips.Death, 1f) })
                    {
                        if (clip == null || clip.humanMotion) continue;
                        var all = model.GetComponentsInChildren<Transform>();
                        var snap = new Quaternion[all.Length]; for (int k = 0; k < all.Length; k++) snap[k] = all[k].localRotation;
                        clip.SampleAnimation(model, clip.length * f);
                        int changed = 0; for (int k = 0; k < all.Length; k++) if (Quaternion.Angle(snap[k], all[k].localRotation) > 0.5f) changed++;
                        Debug.Log($"[VisualCheck] {name} {label}: bones changed {changed}/{all.Length}");
                        Shot(cam, root, name + "_" + label);
                    }
                Object.DestroyImmediate(root);
            }
        }

        static void Shot(Camera cam, GameObject root, string file)
        {
            var b = new Bounds(root.transform.position, Vector3.zero); bool any = false;
            foreach (var r in root.GetComponentsInChildren<Renderer>()) { if (!any) { b = r.bounds; any = true; } else b.Encapsulate(r.bounds); }
            float size = Mathf.Max(b.size.x, b.size.y, b.size.z, 0.5f);
            cam.transform.position = b.center + new Vector3(1f, 0.8f, -1.6f).normalized * size * 2.2f;
            cam.transform.LookAt(b.center);
            var rt = RenderTexture.GetTemporary(512, 512, 24);
            cam.targetTexture = rt; cam.Render();
            RenderTexture.active = rt;
            var tex = new Texture2D(512, 512, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, 512, 512), 0, 0); tex.Apply();
            File.WriteAllBytes("Logs/vis/" + file + ".png", tex.EncodeToPNG());
            Object.DestroyImmediate(tex); RenderTexture.active = null; cam.targetTexture = null; RenderTexture.ReleaseTemporary(rt);
        }
    }
}
