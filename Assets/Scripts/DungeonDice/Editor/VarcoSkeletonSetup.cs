using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;
using UnityEngine.SceneManagement;

namespace DungeonDice.EditorTools
{
    /// <summary>
    /// VARCO 3D로 만든 해골 몬스터(Assets/VARCO3DImports/Skeletons)를 게임용으로 준비한다.
    /// 1) FBX 임포트 설정: 캐릭터/동작 = Humanoid (기존 휴머노이드 클립과 리타겟 공유), 무기 = 뼈대 없음.
    ///    동작 파일(이름에 @)은 클립만 쓰므로 머티리얼을 만들지 않고, 대기/걷기만 반복한다.
    /// 2) 몬스터별 프리팹: 무기를 손 뼈에 붙이고, +Z를 보게 돌리고, 대기 포즈로 굳혀서
    ///    T자 자세의 넓은 팔 폭이 크기 맞춤(Art.Fit)에 끼어들지 않게 한다.
    /// 컴파일 후 한 번 확인해서 필요한 것만 한다. 무기 위치를 손봤다면 프리팹을 직접 고치면 된다 (다시 만들지 않음).
    /// 처음부터 다시 만들려면 메뉴 DungeonDice/Setup VARCO Skeletons.
    /// </summary>
    [InitializeOnLoad]
    static class VarcoSkeletonSetup
    {
        public const string Root = "Assets/VARCO3DImports/Skeletons/";
        /// <summary>VARCO 3D로 만든 다른 캐릭터들 (좀비 · 구울 · 영웅 · NPC). 구조는 Skeletons와 같고, Props/는 뼈대 없는 소품.</summary>
        public const string CharRoot = "Assets/VARCO3DImports/Characters/";
        static readonly string[] Roots = { Root, CharRoot };
        const string Marker = "dd-varco-skeleton-v2";

        enum Slot { RightBlade, LeftBlade, RightUpright, LeftUpright, LeftShield, RightStaff }

        struct Weapon
        {
            public string File; public Slot Slot; public float Size; public float Grip;
            public Weapon(string file, Slot slot, float size, float grip) { File = file; Slot = slot; Size = size; Grip = grip; }
        }

        // Size = 키 대비 무기 길이(가장 긴 변), Grip = 무기 아래에서부터 손잡이 위치 (0~1)
        /// <summary>
        /// 여러 번 휘두르는 긴 VARCO 동작(10~40초)은 게임이 앞부분만 재생하므로 첫 동작 구간만 쓴다 (FBX 프레임, 30fps).
        /// 값을 바꾸면 그 파일만 다시 임포트된다.
        /// </summary>
        static readonly System.Collections.Generic.Dictionary<string, (float First, float Last)> Trims = new()
        {
            // 광전사: 휘두르는 순간(손 속도 최고)이 클립 45% · 0.7초 근처에 오게 첫 휘두름만 (Attack 136f, Whirlwind 132f)
            ["Berserker@Attack"] = (112f, 165f),
            ["Berserker@Whirlwind"] = (108f, 162f),
            ["Bandit_Boss@Smash"] = (23f, 183f),
            ["Necromancer@Summon"] = (213f, 428f),
            ["Pilgrim@Pray"] = (138f, 328f),
            // 무기 교체 (dungeon 플로우): 손이 무기 자리에 닿는 순간에서 자른다 → 그때 무기를 바꾼다
            // 두 손 무기 = standing_object_interaction05, 한 손 검 = inspect_sword_sheathe, 활 = standing_idle51, 지팡이 = spin_turn, 단검 = standing_draw
            ["Swap@Sheathe"] = (158f, 184f),
            ["Swap@Draw"] = (26f, 60f),
            ["Swap@Sword"] = (135f, 201f),
            ["Swap@Bow"] = (371f, 409f),
            ["Swap@Staff"] = (99f, 163f),
            ["Swap@Dagger"] = (57f, 81f),
        };

        static string MarkOf(string file) => Trims.TryGetValue(file, out var t) ? $"{Marker}|{t.First}-{t.Last}" : Marker;

        static readonly (string Root, string Name, Weapon[] Weapons)[] Monsters =
        {
            (Root, "Skeleton_Soldier", new[] { new Weapon("Soldier_Sword", Slot.RightBlade, 0.3f, 0.88f), new Weapon("Soldier_Shield", Slot.LeftShield, 0.24f, 0.5f) }),
            (Root, "Skeleton_Archer", new[] { new Weapon("Archer_Bow", Slot.LeftUpright, 0.36f, 0.5f) }),
            (Root, "Wraith", new Weapon[0]),
            (Root, "Bone_Knight", new[] { new Weapon("Knight_Greatsword", Slot.RightBlade, 0.42f, 0.85f), new Weapon("Knight_Shield", Slot.LeftShield, 0.32f, 0.5f) }),
            (Root, "Wraith_Lord", new[] { new Weapon("WraithLord_Sword", Slot.RightBlade, 0.42f, 0.85f) }),
            (Root, "Skeleton_Mage", new[] { new Weapon("Mage_Staff", Slot.RightUpright, 0.7f, 0.55f) }),
            (CharRoot, "Zombie", new Weapon[0]),
            (CharRoot, "Boss_Zombie", new Weapon[0]),
            (CharRoot, "Ghoul", new Weapon[0]),
            (CharRoot, "Ghoul_Matron", new Weapon[0]),
            (CharRoot, "Plague_Lord", new Weapon[0]),
            (CharRoot, "Golden_Goblin", new Weapon[0]),
            (CharRoot, "Knight", new[] { new Weapon("Knight_Sword", Slot.RightBlade, 0.3f, 0.88f), new Weapon("Knight_Shield", Slot.LeftShield, 0.3f, 0.5f) }),
            (CharRoot, "Archer", new[] { new Weapon("Ranger_Bow", Slot.LeftUpright, 0.4f, 0.5f) }),
            (CharRoot, "Paladin", new[] { new Weapon("Paladin_Sword", Slot.RightBlade, 0.36f, 0.86f), new Weapon("Paladin_Shield", Slot.LeftShield, 0.34f, 0.5f) }),
            (CharRoot, "QuestGiver", new Weapon[0]),
            (CharRoot, "Bandit", new[] { new Weapon("Bandit_Dagger", Slot.RightBlade, 0.16f, 0.8f) }),
            (CharRoot, "Berserker", new[] { new Weapon("Berserker_Greatsword", Slot.RightBlade, 0.6f, 0.86f) }),
            (CharRoot, "Rogue", new[] { new Weapon("Bandit_Dagger", Slot.RightBlade, 0.16f, 0.8f), new Weapon("Bandit_Dagger", Slot.LeftBlade, 0.16f, 0.8f) }),
            (CharRoot, "Shadow_Assassin", new[] { new Weapon("Bandit_Dagger", Slot.RightBlade, 0.2f, 0.8f) }),
            (CharRoot, "Bandit_Boss", new[] { new Weapon("Bandit_Boss_Cleaver", Slot.RightBlade, 0.45f, 0.86f) }),
            (CharRoot, "Ronin", new[] { new Weapon("Ronin_Sword", Slot.RightBlade, 0.45f, 0.88f) }),
            (CharRoot, "Necromancer", new Weapon[0]),   // 지팡이가 모델에 붙어서 나옴
            (CharRoot, "Merchant", new Weapon[0]),
            (CharRoot, "Dark_Merchant", new Weapon[0]),
            (CharRoot, "Pilgrim", new[] { new Weapon("Pilgrim_Staff", Slot.RightUpright, 1.05f, 0.62f) }),
            (CharRoot, "Warrior", new[] { new Weapon("Berserker_Greatsword", Slot.RightBlade, 0.6f, 0.86f) }),
            (CharRoot, "Mage", new[] { new Weapon("Mage_Staff", Slot.RightStaff, 0.95f, 0.55f) }),
            (CharRoot, "Cleric", new[] { new Weapon("Cleric_Staff", Slot.RightStaff, 0.95f, 0.55f) }),
            (CharRoot, "Vampire_Lord", new Weapon[0]),
            (CharRoot, "Orc_Warlord", new[] { new Weapon("Bandit_Boss_Cleaver", Slot.RightBlade, 0.5f, 0.86f) }),
        };

        /// <summary>자기 동작이 없고 다른 동작 팩을 쓰는 캐릭터: 프리팹을 굳힐 대기 자세 (게임에서 트는 것과 같은 클립).</summary>
        static readonly System.Collections.Generic.Dictionary<string, string> BorrowedIdle = new()
        {
            ["Warrior"] = "Assets/ArtLib/Animation/Humonoid/Great Warior/Move/great sword idle.fbx",
            ["Mage"] = "Assets/ArtLib/Animation/Humonoid/Magician/Move/standing idle.fbx",
            ["Cleric"] = "Assets/ArtLib/Animation/Humonoid/Magician/Move/standing idle.fbx",
            ["Vampire_Lord"] = "Assets/ArtLib/Animation/Humonoid/Vampire/Move/Vampire Idle.fbx",
            ["Orc_Warlord"] = CharRoot + "Bandit_Boss/Bandit_Boss@Idle.fbx",
        };

        /// <summary>무기 파일: 그 폴더에 없으면 해골 쪽 무기를 같이 쓴다.</summary>
        static string WeaponPath(string root, string file)
        {
            string p = root + "Weapons/" + file + ".fbx";
            return File.Exists(p) ? p : Root + "Weapons/" + file + ".fbx";
        }

        static VarcoSkeletonSetup()
        {
            EditorApplication.delayCall += () => Run(false);
        }

        [MenuItem("DungeonDice/Setup VARCO Skeletons")]
        static void Menu() => Run(true);

        static void Run(bool force)
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) return;
            var reimported = FixImporters(force);
            bool built = BuildPrefabs(force, reimported);
            if (built || reimported.Count > 0) ArtRegistryBuilder.Build(true);
        }

        // ── 임포트 설정 ─────────────────────────────────
        /// <summary>설정을 바꿔 다시 임포트한 파일들의 폴더 (끝에 /)와 파일 경로.</summary>
        static System.Collections.Generic.HashSet<string> FixImporters(bool force)
        {
            var dirs = new System.Collections.Generic.HashSet<string>();
            var files = Roots.Where(r => AssetDatabase.IsValidFolder(r.TrimEnd('/')))
                .SelectMany(r => Directory.GetFiles(r, "*.fbx", SearchOption.AllDirectories)).Select(p => p.Replace('\\', '/'));
            foreach (var path in files)
            {
                var imp = AssetImporter.GetAtPath(path) as ModelImporter;
                string file = Path.GetFileNameWithoutExtension(path);
                bool prop = path.Contains("/Props/");
                string mark = MarkOf(file) + (prop ? "|bake" : "");
                if (imp == null || (!force && imp.userData == mark)) continue;
                if (path.Contains("/Weapons/") || path.Contains("/Props/"))   // 무기 · 소품: 뼈대 없음
                {
                    imp.animationType = ModelImporterAnimationType.None;
                    imp.importAnimation = false;
                    // 소품: 축 변환을 메시에 굽는다 (안 하면 루트의 -90° 회전을 Art.Fit이 지워서 모델이 선다)
                    if (prop) imp.bakeAxisConversion = true;
                }
                else
                {
                    bool anim = file.Contains("@");
                    imp.animationType = ModelImporterAnimationType.Human;
                    imp.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
                    imp.importAnimation = anim;
                    if (anim)
                    {
                        imp.materialImportMode = ModelImporterMaterialImportMode.None;
                        bool loop = file.EndsWith("@Idle") || file.EndsWith("@Walk");
                        var clips = imp.clipAnimations;
                        if (clips == null || clips.Length == 0) clips = imp.defaultClipAnimations;
                        foreach (var c in clips)
                        {
                            c.loopTime = loop;
                            // 제자리 재생: 루트 회전/높이/위치는 몸에 고정 (이동은 게임 코드가 한다)
                            c.lockRootRotation = true;
                            c.lockRootHeightY = true;
                            c.lockRootPositionXZ = true;
                            c.keepOriginalOrientation = true;
                            c.keepOriginalPositionY = true;
                            c.keepOriginalPositionXZ = true;
                            if (Trims.TryGetValue(file, out var trim)) { c.firstFrame = trim.First; c.lastFrame = trim.Last; }
                        }
                        imp.clipAnimations = clips;
                    }
                }
                if (!file.Contains("@")) SetupMaterial(path, file, imp);
                imp.userData = mark;
                imp.SaveAndReimport();
                dirs.Add(Path.GetDirectoryName(path).Replace('\\', '/') + "/");
                dirs.Add(path);   // 무기는 파일 단위로 본다 (새 무기가 들어와도 다른 무기를 쓰는 프리팹은 그대로)
            }
            return dirs;
        }

        /// <summary>
        /// VARCO FBX의 텍스처는 파일 안에 들어 있어 Unity가 머티리얼에 연결하지 못한다.
        /// 미리 뽑아 둔 Textures/&lt;이름&gt;_BaseColor.png · _Normal.png로 URP Lit 머티리얼을 만들어 FBX 머티리얼 자리에 끼운다.
        /// </summary>
        static void SetupMaterial(string fbxPath, string name, ModelImporter imp)
        {
            string dir = Path.GetDirectoryName(fbxPath).Replace('\\', '/') + "/";
            string texDir = dir + "Textures/";
            var baseTex = LoadTexture(texDir + name + "_BaseColor.png", false);
            var normal = LoadTexture(texDir + name + "_Normal.png", true);
            if (baseTex == null) { Debug.LogWarning("[DungeonDice] 텍스처 없음: " + texDir + name + "_BaseColor.png"); return; }

            string matPath = dir + name + "_Mat.mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
            if (mat == null)
            {
                mat = new Material(Shader.Find("Universal Render Pipeline/Lit"));
                AssetDatabase.CreateAsset(mat, matPath);
            }
            mat.SetTexture("_BaseMap", baseTex);
            mat.SetColor("_BaseColor", Color.white);
            if (normal != null)
            {
                mat.SetTexture("_BumpMap", normal);
                mat.EnableKeyword("_NORMALMAP");
            }
            mat.SetFloat("_Smoothness", 0.25f);
            EditorUtility.SetDirty(mat);

            foreach (var m in AssetDatabase.LoadAllAssetsAtPath(fbxPath).OfType<Material>())
                imp.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), m.name), mat);
        }

        static Texture2D LoadTexture(string path, bool normalMap)
        {
            if (!File.Exists(path)) return null;
            var ti = AssetImporter.GetAtPath(path) as TextureImporter;
            if (ti == null) { AssetDatabase.ImportAsset(path); ti = AssetImporter.GetAtPath(path) as TextureImporter; }
            if (ti != null && normalMap && ti.textureType != TextureImporterType.NormalMap)
            {
                ti.textureType = TextureImporterType.NormalMap;
                ti.SaveAndReimport();
            }
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        // ── 프리팹 ─────────────────────────────────────
        static bool BuildPrefabs(bool force, System.Collections.Generic.HashSet<string> reimported)
        {
            bool any = false;
            foreach (var (root, name, weapons) in Monsters)
            {
                string dir = root + name + "/";
                string prefabPath = dir + name + ".prefab";
                // 다시 만드는 경우: 메뉴(force) · 프리팜 없음 · 그 몬스터나 그 무기 파일을 다시 임포트함 (손본 프리팜을 괜히 덮지 않게)
                bool stale = reimported.Contains(dir) || weapons.Any(w => reimported.Contains(WeaponPath(root, w.File)));
                stale |= ShieldOnArm(AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath));
                if (!force && !stale && AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath) != null) continue;
                var fbx = AssetDatabase.LoadAssetAtPath<GameObject>(dir + name + ".fbx");
                if (fbx == null) continue;

                var scene = EditorSceneManager.NewPreviewScene();
                try
                {
                    if (BuildOne(scene, root, name, fbx, weapons, (BorrowedIdle.TryGetValue(name, out var borrowed) ? LoadClip(borrowed) : LoadClip(dir + name + "@Idle.fbx")) ?? LoadClip(Root + "Skeleton_Soldier/Skeleton_Soldier@Idle.fbx"), prefabPath)) any = true;   // 자기 대기 동작이 아직 없으면 해골 병사 것으로 포즈
                }
                finally { EditorSceneManager.ClosePreviewScene(scene); }
            }
            if (any) AssetDatabase.SaveAssets();
            return any;
        }

        static bool BuildOne(Scene scene, string assetRoot, string name, GameObject fbx, Weapon[] weapons, AnimationClip idle, string prefabPath)
        {
            var root = new GameObject(name);
            SceneManager.MoveGameObjectToScene(root, scene);
            var model = (GameObject)PrefabUtility.InstantiatePrefab(fbx, scene);
            model.transform.SetParent(root.transform, false);

            var anim = model.GetComponentInChildren<Animator>();
            if (anim == null || anim.avatar == null || !anim.avatar.isHuman)
            {
                Debug.LogWarning($"[DungeonDice] {name}: 휴머노이드 아바타가 없어 프리팹을 만들지 않음 (FBX 임포트 설정 확인)");
                return false;
            }
            Transform Bone(HumanBodyBones b) => anim.GetBoneTransform(b);
            var lh = Bone(HumanBodyBones.LeftHand);
            var rh = Bone(HumanBodyBones.RightHand);
            if (lh == null || rh == null) return false;

            // 바인드 포즈(T자) 기준: 오른손 - 왼손 = 오른쪽, 그 수직이 앞
            var right = rh.position - lh.position;
            right.y = 0f;
            var fwd = Vector3.Cross(right.normalized, Vector3.up);
            float h = Bounds(model).size.y;

            foreach (var w in weapons.Where(w => w.Slot != Slot.LeftShield && w.Slot != Slot.RightStaff))
                Attach(scene, assetRoot, w, fwd, h, lh, rh, Bone(HumanBodyBones.LeftLowerArm), Bone(HumanBodyBones.RightLowerArm));

            // 게임은 +Z를 앞으로 본다
            model.transform.localRotation = Quaternion.Inverse(Quaternion.LookRotation(fwd, Vector3.up));

            if (idle != null) Pose(anim, idle);
            // 방패는 대기 자세에서 왼손에 쥐여 준다 (T자 자세에서 팔에 붙이면 팔이 돌아가면서 손에서 벗어난다)
            foreach (var w in weapons.Where(w => w.Slot == Slot.LeftShield))
                AttachShield(scene, assetRoot, w, h, lh, Bone(HumanBodyBones.LeftLowerArm), model.transform.localRotation);
            // 지팡이도 대기 자세에서 오른손에 똑바로 세워 쥐여 준다 (T자 자세에서 세우면 팔을 내릴 때 옆으로 눕는다)
            foreach (var w in weapons.Where(w => w.Slot == Slot.RightStaff))
                Attach(scene, assetRoot, w, Vector3.forward, h, lh, rh, Bone(HumanBodyBones.LeftLowerArm), Bone(HumanBodyBones.RightLowerArm));
            FitSkinBounds(model);

            PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
            Debug.Log($"[DungeonDice] 해골 몬스터 프리팹 생성: {prefabPath} (무기 {weapons.Length}개)");
            return true;
        }

        /// <summary>무기를 손(방패는 아래팔) 뼈에 붙인다. 무기 모델은 위가 +Y로 서 있고 앞면이 캐릭터와 같은 쪽을 본다고 가정.</summary>
        static void Attach(Scene scene, string root, Weapon w, Vector3 fwd, float h, Transform lh, Transform rh, Transform lLower, Transform rLower)
        {
            var src = AssetDatabase.LoadAssetAtPath<GameObject>(WeaponPath(root, w.File));
            if (src == null) { Debug.LogWarning("[DungeonDice] 무기 없음: " + w.File); return; }
            var go = (GameObject)PrefabUtility.InstantiatePrefab(src, scene);
            go.name = "Weapon_" + w.File;   // Art.TryBounds가 크기 계산에서 뺀다
            go.transform.localScale = Vector3.one;
            // 무기가 눕거나 옆으로 놓인 채 만들어졌을 수 있으므로 가장 긴 변을 위(+Y)로 세운 뒤 잰다
            go.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            var raw = Bounds(go).size;
            var longAxis = raw.x >= raw.y && raw.x >= raw.z ? Vector3.right : raw.z >= raw.y ? Vector3.forward : Vector3.up;
            var orient = Quaternion.FromToRotation(longAxis, Vector3.up);
            go.transform.rotation = orient;

            var b = Bounds(go);
            float len = Mathf.Max(0.0001f, b.size.y);
            float k = w.Size * h / len;
            var grip = new Vector3(b.center.x, b.min.y + w.Grip * len, b.center.z);

            Quaternion rot = Quaternion.identity;
            Transform bone;
            Vector3 anchor;
            switch (w.Slot)
            {
                case Slot.RightBlade:
                    rot = Quaternion.FromToRotation(Vector3.down, fwd);   // 칼끝이 앞으로
                    bone = rh; anchor = Palm(rh, rLower, h);
                    break;
                case Slot.LeftBlade:   // 쌍수 무기의 왼손 쪽
                    rot = Quaternion.FromToRotation(Vector3.down, fwd);
                    bone = lh; anchor = Palm(lh, lLower, h);
                    break;
                case Slot.RightUpright:
                case Slot.RightStaff:
                    bone = rh; anchor = Palm(rh, rLower, h);
                    break;
                case Slot.LeftUpright:
                    bone = lh; anchor = Palm(lh, lLower, h);
                    break;
                default:   // LeftShield: 아래팔 바깥(앞)쪽
                    bone = lLower != null ? lLower : lh;
                    var mid = lLower != null ? (lLower.position + lh.position) * 0.5f : lh.position;
                    anchor = mid + fwd * (0.04f * h + Mathf.Min(b.size.x, b.size.z) * k * 0.5f);
                    break;
            }

            go.transform.localScale = Vector3.one * k;
            go.transform.rotation = rot * orient;
            go.transform.position = anchor - rot * (grip * k);
            go.transform.SetParent(bone, true);
        }

        /// <summary>예전 방식(아래팔에 붙인 방패)으로 만든 프리팹인가 → 다시 만든다.</summary>
        static bool ShieldOnArm(GameObject prefab) => prefab != null && prefab.GetComponentsInChildren<Transform>(true)
            .Any(t => t.name.StartsWith("Weapon_") && t.name.EndsWith("_Shield") && t.parent != null && !t.parent.name.EndsWith("Hand"));

        /// <summary>캐릭터가 +Z를 보는 대기 자세에서 방패를 왼손 앞에 세워 붙인다. face = 캐릭터를 +Z로 돌린 회전 (방패 앞면도 같이 돈다).</summary>
        static void AttachShield(Scene scene, string root, Weapon w, float h, Transform lh, Transform lLower, Quaternion face)
        {
            var src = AssetDatabase.LoadAssetAtPath<GameObject>(root + "Weapons/" + w.File + ".fbx");
            if (src == null) { Debug.LogWarning("[DungeonDice] 무기 없음: " + w.File); return; }
            var go = (GameObject)PrefabUtility.InstantiatePrefab(src, scene);
            go.name = "Weapon_" + w.File;
            var t = go.transform;
            t.localScale = Vector3.one;
            t.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            var raw = Bounds(go).size;
            var longAxis = raw.x >= raw.y && raw.x >= raw.z ? Vector3.right : raw.z >= raw.y ? Vector3.forward : Vector3.up;
            t.rotation = face * Quaternion.FromToRotation(longAxis, Vector3.up);
            var size = Bounds(go).size;
            float k = w.Size * h / Mathf.Max(0.0001f, size.y);
            // 기사 방패 모델은 네모 기둥처럼 두껍다 → 앞뒤로 눌러 판으로 만든다
            float flat = Mathf.Min(1f, 0.22f * size.y / Mathf.Max(0.0001f, size.z));
            var depth = Quaternion.Inverse(t.rotation) * Vector3.forward;
            t.localScale = new Vector3(Mathf.Abs(depth.x) > 0.7f ? k * flat : k, Mathf.Abs(depth.y) > 0.7f ? k * flat : k, Mathf.Abs(depth.z) > 0.7f ? k * flat : k);
            var b = Bounds(go);
            var grip = new Vector3(b.center.x, b.min.y + 0.55f * b.size.y, b.min.z);   // 뒷면의 손잡이 자리
            t.position += Palm(lh, lLower, h) + Vector3.forward * (0.015f * h) - grip;
            t.SetParent(lh, true);
        }

        static Vector3 Palm(Transform hand, Transform lower, float h)
        {
            if (lower == null) return hand.position;
            return hand.position + (hand.position - lower.position).normalized * (0.045f * h);
        }

        static Bounds Bounds(GameObject go)
        {
            var rs = go.GetComponentsInChildren<Renderer>(true);
            if (rs.Length == 0) return new Bounds(go.transform.position, Vector3.one);
            var b = rs[0].bounds;
            foreach (var r in rs) b.Encapsulate(r.bounds);
            return b;
        }

        static AnimationClip LoadClip(string path) =>
            AssetDatabase.LoadAllAssetsAtPath(path).OfType<AnimationClip>().FirstOrDefault(c => !c.name.StartsWith("__preview__"));

        /// <summary>대기 동작 첫 프레임으로 뼈를 옮겨 둔다.</summary>
        static void Pose(Animator anim, AnimationClip clip)
        {
            anim.cullingMode = AnimatorCullingMode.AlwaysAnimate;   // 미리보기 씬에는 카메라가 없어, 끄지 않으면 포즈가 뼈에 적용되지 않는다 (T자로 남음)
            anim.Rebind();
            var g = PlayableGraph.Create("DungeonDice.SkeletonPose");
            try
            {
                g.SetTimeUpdateMode(DirectorUpdateMode.Manual);
                var output = AnimationPlayableOutput.Create(g, "Pose", anim);
                var p = AnimationClipPlayable.Create(g, clip);
                p.SetApplyFootIK(false);
                output.SetSourcePlayable(p);
                g.Evaluate(0f);
            }
            finally { g.Destroy(); }
        }

        /// <summary>스킨 메시의 경계 상자를 현재(대기) 포즈로 다시 잡는다. 바인드 포즈의 넓은 T자 폭을 쓰지 않게.</summary>
        static void FitSkinBounds(GameObject model)
        {
            foreach (var smr in model.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                var mesh = new Mesh();
                smr.BakeMesh(mesh, true);
                var v = mesh.vertices;
                Object.DestroyImmediate(mesh);
                if (v.Length == 0) continue;

                var t = smr.transform;
                var toWorld = Matrix4x4.TRS(t.position, t.rotation, Vector3.one);   // BakeMesh(useScale)는 크기만 이미 반영
                var space = smr.rootBone != null ? smr.rootBone : t;
                var b = new Bounds(space.InverseTransformPoint(toWorld.MultiplyPoint3x4(v[0])), Vector3.zero);
                for (int i = 1; i < v.Length; i++) b.Encapsulate(space.InverseTransformPoint(toWorld.MultiplyPoint3x4(v[i])));
                smr.localBounds = b;
            }
        }
    }
}
