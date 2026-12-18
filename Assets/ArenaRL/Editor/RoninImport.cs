using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Rendering.Universal.ShaderGUI;
using UnityEngine;

namespace ArenaRL.EditorTools
{
    /// R11 female ronin, 100 joints and 24 animation clips. One skinned actor, a mounted
    /// katana and a saya. Retain R10 surface identifiers for stable material and texture GUIDs.
    /// The blade submesh has a separate UV layout for the hamon and combat state tint.
    /// Rebuild the FBX with ArtSource/Ronin2/tools/r10_build.py --r11.
    public static class RoninImport
    {
        public const string Dir = "Assets/ArenaRL/Art/Ronin";
        public const string RoninPath = Dir + "/Ronin_r11.fbx";
        public const string FaceTexPath = Dir + "/Ronin_Face.png";
        public const string FaceMatPath = Dir + "/Ronin_Face.mat";
        public const string MatDir = Dir + "/Materials";
        /// Baked textures go here, named "<material>_BaseColor", "<material>_Normal", "<material>_Mask" (.png, .tga or .jpg).
        public const string TexDir = Dir + "/Textures";
        public const string OutlineMatPath = Dir + "/Ronin_HitOutline.mat";
        const string OutlineShaderPath = "Assets/ArenaRL/Art/Shaders/ArenaHitOutline.shader";
        const string FaceSource = "KN_FaceTex";                       // the face overlay's material name in the FBX
        static readonly string[] Looping = { "Idle_swordRight", "Walking", "Run_swordRight", "Katana_Hold", "Stride", "Footwork", "Jump" };

        // Gi colours per team (sRGB). Blue (proposed, round 4): 345896, the maker's value so the textured gi reads as a steady
        // mid indigo; it was 2c4a7e (the student's ref 2, round 2). Red (proposed): ref 1's gi, the value the
        // maker uses in Blender (r2_build.py 843a36). Re-measured 2026-12-15, median of four gi patches of ref 1: 873f39
        // front chest, 793832 side, 74342e sleeve, 6e322e back. The old red (1, 0.3, 0.25) read orange. The effects
        // (trail, slash, wind-up glow) keep the brighter FighterView.teamColor.
        public static readonly Color BlueGi = Hex("485a79"), RedGi = Hex("954d44");

        static Color Hex(string h) => new Color(System.Convert.ToInt32(h.Substring(0, 2), 16) / 255f,
            System.Convert.ToInt32(h.Substring(2, 2), 16) / 255f, System.Convert.ToInt32(h.Substring(4, 2), 16) / 255f, 1f);

        /// Point a FighterView at the ronin. Same rig and clips as the samurai (D-028), so the samurai's measured phase times
        /// and bone names apply unchanged. Bone names are the UAL skeleton's; phase times (s) were measured in Blender
        /// (samurai_export.measure: the frames where the katana tip moves fastest, 30 fps). Recovery ends ~0.5 s after the
        /// cut, not at the clip's end, and the layer then fades to the hold over ~0.2 s (the clips end in their own stance).
        public static void AssignRonin(FighterView view)
        {
            view.contactMaterial = AssetDatabase.LoadAssetAtPath<Material>(Dir + "/FootContact.mat");
            view.dodgeFlicker = false;
            view.knightModel = AssetDatabase.LoadAssetAtPath<GameObject>(RoninPath);
            view.knightClips = AssetDatabase.LoadAllAssetsAtPath(RoninPath).OfType<AnimationClip>()
                .Where(c => !c.name.StartsWith("__preview")).ToArray();
            view.giColor = view.teamColor.b > view.teamColor.r ? BlueGi : RedGi;
            view.hitOutlineMaterial = AssetDatabase.LoadAssetAtPath<Material>(OutlineMatPath);
            view.comboWindEnd = new[] { 0.200f, 0.200f, 0.567f, 0.200f };
            view.comboActiveEnd = new[] { 0.300f, 0.300f, 0.700f, 0.333f };
            view.comboEnd = new[] { 0.800f, 0.800f, 1.200f, 0.833f };
            view.heavyWindEnd = 0.333f; view.heavyActiveEnd = 0.500f; view.heavyEnd = 1.367f;
            view.stepDodgeEnd = 0.30f; view.stepEnd = 0.467f;              // samurai_steps.py: low point held to frame 9, stance again at frame 14
            view.legRootBone = "pelvis"; view.counterBone = "spine_01";
            view.footLBone = "foot_l"; view.footRBone = "foot_r";
            view.upperBodyKey = "spine_01";
            view.attackFadeOut = 5f;
            view.upperFollowsRefPelvis = true;
            view.modelYaw = 180f;
        }

        /// Batch: -executeMethod ArenaRL.EditorTools.RoninImport.UseRoninInScene. Edits Arena.unity in place (D-021 rule):
        /// only the FighterView fields change, so object IDs and order stay the same and the headless baseline still applies.
        public static void BuildRoninReview()
        {
            UseRoninInScene();
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(RoninPath);
            var skin = model.GetComponentInChildren<SkinnedMeshRenderer>(true);
            var clips = AssetDatabase.LoadAllAssetsAtPath(RoninPath).OfType<AnimationClip>().Where(c => !c.name.StartsWith("__preview")).ToArray();
            if (skin == null || skin.sharedMaterials.Any(m => m == null || m.shader == null || !m.shader.isSupported) || clips.Length < 20)
                throw new System.InvalidOperationException("Ronin review has missing assets");
            foreach (var m in skin.sharedMaterials)
            {
                if (!(m.name.StartsWith("R8_") || m.name.StartsWith("R10_") || m.name == "Armor_Brocade")) continue;
                bool mapped = m.GetTexture("_BaseMap") != null && m.GetTexture("_BumpMap") != null &&
                              (m.name == "R8_Mantle" || m.name == "R10_Mantle" || m.GetTexture("_MetallicGlossMap") != null);
                if (!mapped) throw new System.InvalidOperationException($"Check texture bindings on {m.name}");
            }
            var blade = model.GetComponentsInChildren<MeshRenderer>(true)
                .SelectMany(r => r.sharedMaterials).FirstOrDefault(m => m && m.name == "R11_Blade");
            if (!blade || blade.shader.name != "ArenaRL/FoldedSteel" || clips.Length != 24 || skin.bones.Length != 100)
                throw new System.InvalidOperationException("Incorrect R11 model, animation, or blade binding");
            Debug.Log($"[RoninReview] clips={clips.Length} verts={skin.sharedMesh.vertexCount} bones={skin.bones.Length} surfaces={string.Join(",", skin.sharedMaterials.Select(m => m.name))}");
            ArenaBuild.BuildWindows();
        }

        [MenuItem("ArenaRL/Ronin/Use ronin in open scene")]
        public static void UseRoninInScene()
        {
            Setup();
            var scene = UnityEditor.SceneManagement.EditorSceneManager.GetActiveScene();
            if (!scene.path.EndsWith("Arena.unity"))
                scene = UnityEditor.SceneManagement.EditorSceneManager.OpenScene("Assets/ArenaRL/Scenes/Arena.unity");
            var views = Object.FindObjectsByType<FighterView>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            foreach (var v in views) { AssignRonin(v); EditorUtility.SetDirty(v); }
            ForestScenery.ApplyPortraitLighting(scene);
            UnityEditor.SceneManagement.EditorSceneManager.SaveScene(scene);
            Debug.Log($"[ArenaRL] ronin assigned to {views.Length} fighters");
        }

        /// Smoothness and metallic per surface, from the material name, used while there is no mask texture. All (proposed):
        /// cloth matte (the maker's Blender roughness 0.88-0.95 for gi, hakama, cloth and straw gives 1 - roughness =
        /// 0.05-0.12), skin and hair a little glossier, lacquer glossy, the blade a polished metal.
        public static (float metallic, float smooth) SurfaceOf(string name)
        {
            string n = name.ToLowerInvariant();
            if (n.Contains("blade")) return (1f, 0.8f);
            if (n.Contains("steel")) return (1f, 0.6f);
            if (n.Contains("brass") || n.Contains("gold")) return (1f, 0.55f);
            if (n.Contains("iron")) return (1f, 0.45f);
            if (n.Contains("lacquer")) return (0f, 0.7f);
            if (n.Contains("horn")) return (0f, 0.5f);
            if (n.Contains("hair")) return (0f, 0.45f);
            if (n.Contains("skin") || n.Contains("scar") || n.Contains("face")) return (0f, 0.4f);
            if (n.Contains("wood")) return (0f, 0.35f);
            if (n.Contains("same") || n.Contains("black")) return (0f, 0.3f);
            if (n.Contains("straw")) return (0f, 0.05f);
            return (0f, 0.12f);                                        // cloth: gi, lining, hakama, cloth, tabi, cords, tsuka-ito
        }

        /// Strength of the baked AO (mask G) per surface (proposed). Round 4, measured at the body's own UVs (Report,
        /// 2026-12-15): AO below 0.1 at 33% of the hand vertices and 48% of head/neck skin, against 11-12% for cloth and gi
        /// and 20% for hair (66% in round 3, when hair also had 0.5). URP applies this AO to indirect light only, and the
        /// renderer already adds SSAO, so skin gets half strength; everything else full.
        public static float OcclusionOf(string name)
        {
            return name.ToLowerInvariant().Contains("skin") ? 0.23f : 1f;
        }

        [MenuItem("ArenaRL/Ronin/Apply ronin import settings")]
        public static void Setup()
        {
            var contact = AssetDatabase.LoadAssetAtPath<Material>(Dir + "/FootContact.mat");
            if (contact == null)
            {
                var shader = AssetDatabase.LoadAssetAtPath<Shader>("Assets/ArenaRL/Art/Shaders/FootContact.shader");
                AssetDatabase.CreateAsset(new Material(shader), Dir + "/FootContact.mat");
            }
            // face texture: drawn features on a transparent background; alpha is the cut-out mask
            var ti = (TextureImporter)AssetImporter.GetAtPath(FaceTexPath);
            if (ti != null)
            {
                ti.textureType = TextureImporterType.Default;
                ti.sRGBTexture = true;
                ti.alphaSource = TextureImporterAlphaSource.FromInput;
                ti.alphaIsTransparency = true;
                ti.wrapMode = TextureWrapMode.Clamp;
                ti.mipmapEnabled = true;
                ti.SaveAndReimport();
            }

            var lit = Shader.Find("Universal Render Pipeline/Lit");
            var face = AssetDatabase.LoadAssetAtPath<Material>(FaceMatPath);
            if (face == null) { face = new Material(lit) { name = "Ronin_Face" }; AssetDatabase.CreateAsset(face, FaceMatPath); }
            face.shader = lit;
            face.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>(FaceTexPath));
            face.SetColor("_BaseColor", Color.white);
            face.SetFloat("_AlphaClip", 1f);                            // cut-out: the features only; the skin shows around them
            face.SetFloat("_Cutoff", 0.5f);
            SetupLit(face, "Skin", null);

            // hit-stun cue (D-039): outline and rim, drawn by FighterView's second skinned renderer
            var outlineShader = AssetDatabase.LoadAssetAtPath<Shader>(OutlineShaderPath);
            var outline = AssetDatabase.LoadAssetAtPath<Material>(OutlineMatPath);
            if (outline == null) { outline = new Material(outlineShader) { name = "Ronin_HitOutline" }; AssetDatabase.CreateAsset(outline, OutlineMatPath); }
            outline.shader = outlineShader;
            EditorUtility.SetDirty(outline);

            var mi = (ModelImporter)AssetImporter.GetAtPath(RoninPath);
            if (mi == null) { Debug.LogError("[ArenaRL] " + RoninPath + " not found"); return; }
            // Texture imports can reload the model importer and clear pending remaps.
            // Resolve every surface first, then bind the final asset identifiers in a single pass.
            EnsureLitMaterials(lit);
            mi = (ModelImporter)AssetImporter.GetAtPath(RoninPath);
            mi.animationType = ModelImporterAnimationType.Generic;
            mi.preserveHierarchy = true;
            mi.isReadable = true;                                       // katana tip and the hit-stun outline mesh read its vertices
            mi.importAnimation = true;
            mi.importCameras = false; mi.importLights = false;
            mi.animationCompression = ModelImporterAnimationCompression.Off;
            mi.resampleCurves = false;                                  // keep the 30 fps keys as baked
            mi.importTangents = ModelImporterTangents.CalculateMikk;    // MikkTSpace, the tangent space Blender bakes normal maps in
            // Keep every authored influence (r6: 160 shoulder/hair vertices have 5-6; the "Standard" 4-bone cut moved them by
            // up to 49 mm, WeightReport). The player's quality level (Ultra) skins with unlimited weights.
            mi.skinWeights = ModelImporterSkinWeights.Custom;
            mi.maxBonesPerVertex = 8;
            mi.minBoneWeight = 0.001f;
            mi.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), FaceSource), face);
            foreach (var guid in AssetDatabase.FindAssets("t:Material", new[] { MatDir }))
            {
                var m = AssetDatabase.LoadAssetAtPath<Material>(AssetDatabase.GUIDToAssetPath(guid));
                mi.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), m.name), m);
            }
            var clips = mi.defaultClipAnimations;
            foreach (var c in clips)
            {
                string n = c.name.Contains("|") ? c.name.Substring(c.name.LastIndexOf('|') + 1) : c.name;
                c.name = n;
                c.loopTime = Looping.Contains(n);
                c.lockRootPositionXZ = false;
            }
            mi.clipAnimations = clips;
            mi.SaveAndReimport();
            AssetDatabase.SaveAssets();
        }

        /// One URP Lit .mat per FBX material (except the face overlay), made the first time a name appears, with the
        /// model's own flat colour, and remapped onto the model. Existing .mat files keep their colour; the shader settings
        /// and textures are applied again every time, so this code is where the values live.
        static void EnsureLitMaterials(Shader lit)
        {
            if (!AssetDatabase.IsValidFolder(MatDir)) AssetDatabase.CreateFolder(Dir, "Materials");
            // Materials still embedded in the FBX = names not remapped yet (a new export can bring new ones).
            foreach (var src in AssetDatabase.LoadAllAssetsAtPath(RoninPath).OfType<Material>())
            {
                if (src.name == FaceSource) continue;
                string path = $"{MatDir}/{src.name}.mat";
                if (AssetDatabase.LoadAssetAtPath<Material>(path) != null) continue;
                var m = new Material(lit) { name = src.name };
                m.SetColor("_BaseColor", src.HasProperty("_BaseColor") ? src.GetColor("_BaseColor") : Color.white);
                AssetDatabase.CreateAsset(m, path);
            }
            int n = 0, textured = 0;
            foreach (var guid in AssetDatabase.FindAssets("t:Material", new[] { MatDir }))
            {
                var m = AssetDatabase.LoadAssetAtPath<Material>(AssetDatabase.GUIDToAssetPath(guid));
                if (m.name == "R11_Blade")
                {
                    var steel = AssetDatabase.LoadAssetAtPath<Shader>("Assets/ArenaRL/Art/Shaders/FoldedSteel.shader");
                    if (!steel || ShaderUtil.ShaderHasError(steel)) throw new System.InvalidOperationException("Blade shader missing");
                    m.shader = steel;
                    m.SetColor("_BaseColor", new Color(.8f,.82f,.86f));
                    m.SetColor("_EmissionColor",Color.black);
                    EditorUtility.SetDirty(m);
                    n++;
                    continue;
                }
                m.shader = lit;
                if (m.name.StartsWith("R8_") || m.name.StartsWith("R10_") || m.name == "Armor_Brocade")
                {
                    if (SetupLit(m, m.name, TexDir)) textured++;
                }
                n++;
            }
            Debug.Log($"[ArenaRL] ronin: {n} URP materials in {MatDir}, {textured} with textures from {TexDir}");
        }

        /// URP Lit settings for one skin material. Textures, if found in texDir: base colour (sRGB), normal map, and a
        /// channel-packed mask (R metallic, G occlusion, A smoothness; linear) that goes into both the Metallic and the
        /// Occlusion slots, as the Unity 6000.3 manual says ("Assign a channel-packed texture to a URP material").
        /// Returns true if any texture was assigned.
        static bool SetupLit(Material m, string surfaceName, string texDir)
        {
            var (metallic, smooth) = SurfaceOf(surfaceName);
            m.SetFloat("_WorkflowMode", 1f);                            // metallic workflow
            m.SetFloat("_Metallic", metallic);
            m.SetFloat("_Smoothness", smooth);
            m.SetFloat("_SmoothnessTextureChannel", 0f);                // smoothness from the mask's alpha
            bool any = false;
            if (texDir != null)
            {
                var baseTex = FindTex(texDir, m.name + "_BaseColor", TextureImporterType.Default, true);
                var normal = FindTex(texDir, m.name + "_Normal", TextureImporterType.NormalMap, false);
                var mask = FindTex(texDir, m.name + "_Mask", TextureImporterType.Default, false);
                if (baseTex != null)
                {
                    m.SetTexture("_BaseMap", baseTex);
                    // The texture carries the colour; only the gi keeps a tint (FighterView multiplies it by giColor).
                    if (!m.name.StartsWith("Armor")) m.SetColor("_BaseColor", Color.white);
                    any = true;
                }
                if (normal != null) { m.SetTexture("_BumpMap", normal); m.SetFloat("_BumpScale", 1f); any = true; }
                if (mask != null)
                {
                    m.SetTexture("_MetallicGlossMap", mask);
                    m.SetTexture("_OcclusionMap", mask);
                    m.SetFloat("_OcclusionStrength", OcclusionOf(m.name));
                    m.SetFloat("_Smoothness", 1f);                      // URP multiplies the mask's alpha by this
                    any = true;
                }
            }
            // Emission on (black) in the asset: FighterView sets the wind-up glow and the hit flash at run time, and a player
            // build keeps the _EMISSION variant only if a material in the build uses it. RealtimeEmissive keeps URP's
            // keyword setup from switching it off for a black colour.
            m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
            BaseShaderGUI.SetMaterialKeywords(m, LitGUI.SetMaterialKeywords);   // URP's own keyword and queue setup
            if (surfaceName == "Ronin_Cloth" || surfaceName == "Armor_Gi" || surfaceName == "Armor_Panels") m.SetFloat("_Cull", 0);
            if (surfaceName == "Skin") m.SetFloat("_BumpScale", .52f);
            if (surfaceName == "Armor_Brocade" || surfaceName == "R8_Craft") m.SetFloat("_Cull", 0);
            if (surfaceName == "R10_Visage") m.SetFloat("_BumpScale", .55f);
            if (surfaceName == "R10_Mane") m.SetFloat("_BumpScale", .8f);
            if (surfaceName == "R8_Face") m.SetFloat("_BumpScale", .63f);
            if (surfaceName == "R8_Mantle" || surfaceName == "R10_Mantle")
            {
                m.SetFloat("_Smoothness", .19f);
                m.SetFloat("_BumpScale", .8f);
            }
            if (surfaceName == "Ronin_Fur" || surfaceName == "R8_Mantle" || surfaceName == "R10_Mantle")
            {
                m.SetFloat("_Cull", 0);
                m.SetFloat("_AlphaClip", 1f);
                m.SetFloat("_Cutoff", .46f);
                m.SetOverrideTag("RenderType", "TransparentCutout");
                m.EnableKeyword("_ALPHATEST_ON");
                m.renderQueue = (int)UnityEngine.Rendering.RenderQueue.AlphaTest;
            }
            if (surfaceName == "Ronin_Visage") m.SetFloat("_Smoothness", .28f);
            if (surfaceName == "R10_Visage" || surfaceName == "R10_Mane" || surfaceName == "R10_Fringe" || surfaceName == "R10_Iris" || surfaceName == "R10_Mantle")
            {
                var shader = AssetDatabase.LoadAssetAtPath<Shader>("Assets/ArenaRL/Art/Shaders/Hanae.shader");
                if (shader == null || ShaderUtil.ShaderHasError(shader))
                    throw new System.InvalidOperationException("Hanae surface shader is missing or has compile errors");
                m.shader = shader;
                bool hair = surfaceName == "R10_Mane" || surfaceName == "R10_Fringe", eye = surfaceName == "R10_Iris";
                m.SetShaderPassEnabled("SkinProfile", surfaceName == "R10_Visage");
                m.SetFloat("_Eyes", eye ? 1 : 0);
                m.SetFloat("_Hair", hair ? 1 : 0);
                bool fur = surfaceName == "R10_Mantle";
                m.SetFloat("_Fur", fur ? 1 : 0);
                if (fur) m.EnableKeyword("_RONIN_FUR");
                else m.DisableKeyword("_RONIN_FUR");
                m.DisableKeyword("_RONIN_EYES");
                m.DisableKeyword("_RONIN_HAIR");
                if (eye) m.EnableKeyword("_RONIN_EYES");
                if (hair) m.EnableKeyword("_RONIN_HAIR");
                if (surfaceName == "R10_Fringe" || fur)
                {
                    m.SetFloat("_Cull", 0);
                    m.SetFloat("_BumpScale", .62f);
                    m.SetFloat("_AlphaClip", 1);
                    m.SetFloat("_Cutoff", fur ? .31f : .39f);
                    m.SetOverrideTag("RenderType","TransparentCutout");
                    m.EnableKeyword("_ALPHATEST_ON");
                    m.renderQueue = (int)UnityEngine.Rendering.RenderQueue.AlphaTest;
                }
            }
            m.EnableKeyword("_EMISSION");
            EditorUtility.SetDirty(m);
            return any;
        }

        /// Batch: -executeMethod ArenaRL.EditorTools.RoninImport.WeightReport. How many bone influences the FBX really has and
        /// what Unity's 4-bone import cut (Skin Weights "Standard") does to the shape: imports once with up to 32 influences,
        /// counts influences per vertex, and for every vertex with more than 4 compares its skinned position with all weights
        /// and with the top 4 (renormalised) over the locomotion, step, attack and death clips (30 fps), in game metres
        /// (the model scaled to FighterView.knightHeight 1.95 m). Then puts the import setting back as it was.
        [MenuItem("ArenaRL/Ronin/Report skin weights")]
        public static void WeightReport()
        {
            var mi = (ModelImporter)AssetImporter.GetAtPath(RoninPath);
            var mode = mi.skinWeights; int maxB = mi.maxBonesPerVertex; float minW = mi.minBoneWeight;
            var sb = new System.Text.StringBuilder($"[ArenaRL] ronin skin weights (import was {mode}, max {maxB}, min weight {minW})\n");
            mi.skinWeights = ModelImporterSkinWeights.Custom; mi.maxBonesPerVertex = 32; mi.minBoneWeight = 0.001f;
            mi.SaveAndReimport();
            GameObject go = null;
            try
            {
                go = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(RoninPath));
                var smr = go.GetComponentInChildren<SkinnedMeshRenderer>(true);
                var mesh = smr.sharedMesh; var bones = smr.bones; var bind = mesh.bindposes; var v = mesh.vertices;
                float scale = 1.95f / Mathf.Max(0.01f, smr.bounds.size.y);
                var counts = mesh.GetBonesPerVertex(); var all = mesh.GetAllBoneWeights();
                var start = new int[v.Length]; int acc = 0, maxCount = 0;
                var hist = new int[33];
                for (int i = 0; i < v.Length; i++) { start[i] = acc; acc += counts[i]; hist[counts[i]]++; maxCount = Mathf.Max(maxCount, counts[i]); }
                sb.Append($"  vertices {v.Length}, influences per vertex: {string.Join(", ", Enumerable.Range(1, maxCount).Select(k => $"{k}: {hist[k]}"))}\n");
                // vertices with more than 4: weight beyond the top 4, grouped by their strongest bone
                var over = new System.Collections.Generic.List<int>();
                float lostMax = 0f, lostSum = 0f;
                var byBone = new System.Collections.Generic.Dictionary<string, int>();
                for (int i = 0; i < v.Length; i++)
                {
                    if (counts[i] <= 4) continue;
                    over.Add(i);
                    var w = Enumerable.Range(start[i], counts[i]).Select(j => all[j]).OrderByDescending(b => b.weight).ToArray();
                    float lost = w.Skip(4).Sum(b => b.weight);
                    lostMax = Mathf.Max(lostMax, lost); lostSum += lost;
                    string bn = bones[w[0].boneIndex].name;
                    byBone[bn] = (byBone.TryGetValue(bn, out var c) ? c : 0) + 1;
                }
                if (over.Count == 0) { sb.Append("  no vertex has more than 4 influences\n"); }
                else
                {
                    sb.Append($"  {over.Count} vertices with more than 4: weight beyond the top 4 mean {lostSum / over.Count:0.000}, max {lostMax:0.000}\n");
                    sb.Append($"  strongest bone of those: {string.Join(", ", byBone.OrderByDescending(p => p.Value).Take(10).Select(p => $"{p.Key} {p.Value}"))}\n");
                    var clips = AssetDatabase.LoadAllAssetsAtPath(RoninPath).OfType<AnimationClip>().Where(c => !c.name.StartsWith("__preview")).ToArray();
                    var mats = new Matrix4x4[bones.Length];
                    foreach (var c in clips.Where(c => c.name.StartsWith("Katana_Step") || c.name == "Walking" || c.name == "Run_swordRight"
                                                       || c.name == "Katana_Heavy" || c.name == "Katana_N3" || c.name == "Death" || c.name == "Idle_swordRight").OrderBy(c => c.name))
                    {
                        float worst = 0f; int worstV = -1; float worstT = 0f;
                        int n = Mathf.Max(1, Mathf.RoundToInt(c.length * 30f));
                        for (int f = 0; f <= n; f++)
                        {
                            c.SampleAnimation(go, f / 30f);
                            for (int b = 0; b < bones.Length; b++) mats[b] = bones[b].localToWorldMatrix * bind[b];
                            foreach (int i in over)
                            {
                                var w = Enumerable.Range(start[i], counts[i]).Select(j => all[j]).OrderByDescending(b => b.weight).ToArray();
                                Vector3 pAll = Vector3.zero, p4 = Vector3.zero; float s4 = 0f;
                                for (int k = 0; k < w.Length; k++)
                                {
                                    var q = mats[w[k].boneIndex].MultiplyPoint3x4(v[i]);
                                    pAll += q * w[k].weight;
                                    if (k < 4) { p4 += q * w[k].weight; s4 += w[k].weight; }
                                }
                                p4 /= Mathf.Max(1e-6f, s4);
                                float d = (pAll - p4).magnitude * scale;
                                if (d > worst) { worst = d; worstV = i; worstT = f / 30f; }
                            }
                        }
                        string wb = worstV >= 0 ? bones[Enumerable.Range(start[worstV], counts[worstV]).Select(j => all[j]).OrderByDescending(b => b.weight).First().boneIndex].name : "-";
                        sb.Append($"  {c.name}: largest 4-bone vs all-bone difference {worst * 1000f:0.0} mm (vertex {worstV}, strongest bone {wb}, t {worstT:0.000}s)\n");
                    }
                }
            }
            finally
            {
                if (go != null) Object.DestroyImmediate(go);
                mi.skinWeights = mode; mi.maxBonesPerVertex = maxB; mi.minBoneWeight = minW;
                mi.SaveAndReimport();
            }
            Debug.Log(sb.ToString());
        }

        /// Batch: -executeMethod ArenaRL.EditorTools.RoninImport.Report. Logs what FighterView depends on, so a new export can
        /// be checked against the old one: renderers and their materials, bone count, clips, and per attack/step clip the
        /// katana tip speed (30 fps): peak frame and the first/last frame above half the peak (the cut). Same numbers as the
        /// old export = AssignRonin's phase times still hold.
        [MenuItem("ArenaRL/Ronin/Report model")]
        public static void Report()
        {
            var src = AssetDatabase.LoadAssetAtPath<GameObject>(RoninPath);
            var go = Object.Instantiate(src);
            var sb = new System.Text.StringBuilder("[ArenaRL] ronin report " + RoninPath + "\n");
            foreach (var r in go.GetComponentsInChildren<Renderer>(true))
            {
                var smr = r as SkinnedMeshRenderer;
                var mesh = smr != null ? smr.sharedMesh : r.GetComponent<MeshFilter>()?.sharedMesh;
                sb.Append($"  renderer {r.name} ({r.GetType().Name}) parent {r.transform.parent?.name} mats [{string.Join(", ", r.sharedMaterials.Select(m => m != null ? m.name : "null"))}]");
                if (mesh != null) sb.Append($" verts {mesh.vertexCount} submeshes {mesh.subMeshCount} uv {mesh.uv.Length > 0} tangents {mesh.tangents.Length > 0}");
                if (smr != null) sb.Append($" bones {smr.bones.Length}");
                sb.Append('\n');
            }
            var clips = AssetDatabase.LoadAllAssetsAtPath(RoninPath).OfType<AnimationClip>().Where(c => !c.name.StartsWith("__preview")).OrderBy(c => c.name).ToArray();
            sb.Append($"  clips {clips.Length}: {string.Join(", ", clips.Select(c => $"{c.name} {c.length:0.000}s"))}\n");
            var katana = go.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == "Katana");
            var kmf = katana != null ? katana.GetComponent<MeshFilter>() : null;
            if (kmf != null)
            {
                var b = kmf.sharedMesh.bounds;
                int ax = b.size.x >= b.size.y && b.size.x >= b.size.z ? 0 : b.size.y >= b.size.z ? 1 : 2;
                float sign = Mathf.Abs(b.max[ax]) >= Mathf.Abs(b.min[ax]) ? 1f : -1f, best = float.NegativeInfinity;
                Vector3 tipLocal = b.center;
                foreach (var v in kmf.sharedMesh.vertices) if (v[ax] * sign > best) { best = v[ax] * sign; tipLocal = v; }
                sb.Append($"  katana tip (local) {tipLocal.x:0.0000} {tipLocal.y:0.0000} {tipLocal.z:0.0000}, bounds {b.size}\n");
                foreach (var c in clips.Where(c => c.name.StartsWith("Katana_N") || c.name == "Katana_Heavy" || c.name.StartsWith("Katana_Step")))
                {
                    int n = Mathf.RoundToInt(c.length * 30f);
                    var sp = new float[n + 1]; Vector3 prev = Vector3.zero;
                    for (int i = 0; i <= n; i++)
                    {
                        c.SampleAnimation(go, i / 30f);
                        var p = katana.TransformPoint(tipLocal);
                        sp[i] = i > 0 ? (p - prev).magnitude * 30f : 0f; prev = p;
                    }
                    int peak = System.Array.IndexOf(sp, sp.Max());
                    int first = System.Array.FindIndex(sp, s => s > 0.5f * sp[peak]), last = System.Array.FindLastIndex(sp, s => s > 0.5f * sp[peak]);
                    sb.Append($"  {c.name}: peak {peak / 30f:0.000}s ({sp[peak]:0.0} m/s), above half {first / 30f:0.000}-{last / 30f:0.000}s\n");
                }
            }
            else sb.Append("  no Katana MeshFilter found\n");

            // Baked AO (mask G) at each body vertex's UV, grouped by the bone with the largest weight (hands, head, rest),
            // per material. Reads the PNG files directly, so the imported textures need no Read/Write.
            var body = go.GetComponentsInChildren<SkinnedMeshRenderer>(true).FirstOrDefault();
            if (body != null && body.sharedMesh.isReadable)
            {
                var mesh = body.sharedMesh; var uv = mesh.uv; var bw = mesh.boneWeights; var bones = body.bones;
                for (int s = 0; s < mesh.subMeshCount && s < body.sharedMaterials.Length; s++)
                {
                    string mat = body.sharedMaterials[s].name, file = $"{TexDir}/{mat}_Mask.png";
                    if (!File.Exists(file) || uv.Length == 0) continue;
                    var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false, true);
                    tex.LoadImage(File.ReadAllBytes(file));
                    var verts = new System.Collections.Generic.HashSet<int>(mesh.GetTriangles(s));
                    var groups = new System.Collections.Generic.Dictionary<string, (int n, int lo, float sum)>();
                    foreach (int v in verts)
                    {
                        string bn = bones[bw[v].boneIndex0].name.ToLowerInvariant();
                        string g = bn.Contains("hand") || bn.Contains("thumb") || bn.Contains("index") || bn.Contains("middle") || bn.Contains("ring") || bn.Contains("pinky")
                            ? "hands" : bn.Contains("head") || bn.Contains("neck") ? "head/neck" : "rest";
                        float ao = tex.GetPixelBilinear(uv[v].x, uv[v].y).g;
                        groups.TryGetValue(g, out var a);
                        groups[g] = (a.n + 1, a.lo + (ao < 0.1f ? 1 : 0), a.sum + ao);
                    }
                    foreach (var kv in groups)
                        sb.Append($"  AO {mat} {kv.Key}: {kv.Value.n} verts, mean {kv.Value.sum / kv.Value.n:0.00}, below 0.1 {100f * kv.Value.lo / kv.Value.n:0}%\n");
                    Object.DestroyImmediate(tex);
                }
            }
            Object.DestroyImmediate(go);
            Debug.Log(sb.ToString());
        }

        static Texture2D FindTex(string dir, string stem, TextureImporterType type, bool srgb)
        {
            foreach (var ext in new[] { ".png", ".tga", ".jpg" })
            {
                string p = $"{dir}/{stem}{ext}";
                if (!File.Exists(p)) continue;
                var ti = (TextureImporter)AssetImporter.GetAtPath(p);
                // Preserve the painted sclera, eyelid and lip transitions through the close-up.
                bool face = stem.StartsWith("R10_Visage") || stem.StartsWith("R10_Iris");
                bool locks = stem == "R10_Fringe_BaseColor" || stem == "R10_Mantle_BaseColor";
                if (ti && locks && (!ti.alphaIsTransparency || ti.anisoLevel != 8 || !ti.mipMapsPreserveCoverage ||
                    ti.textureCompression != TextureImporterCompression.CompressedHQ))
                {
                    ti.alphaIsTransparency = true;
                    ti.mipMapsPreserveCoverage = true;
                    ti.alphaTestReferenceValue = stem.StartsWith("R10_Mantle") ? .31f : .39f;
                    ti.anisoLevel = 8;
                    ti.textureCompression = TextureImporterCompression.CompressedHQ;
                    ti.SaveAndReimport();
                }
                if (ti != null && (ti.textureType != type || (type != TextureImporterType.NormalMap && ti.sRGBTexture != srgb) ||
                    (face && (ti.maxTextureSize != 4096 || ti.npotScale != TextureImporterNPOTScale.None ||
                        ti.textureCompression != TextureImporterCompression.Uncompressed))))
                {
                    if (face)
                    {
                        ti.maxTextureSize = 4096;
                        ti.npotScale = TextureImporterNPOTScale.None;
                        ti.textureCompression = TextureImporterCompression.Uncompressed;
                    }
                    ti.textureType = type;
                    if (type != TextureImporterType.NormalMap) ti.sRGBTexture = srgb;
                    ti.SaveAndReimport();
                }
                return AssetDatabase.LoadAssetAtPath<Texture2D>(p);
            }
            return null;
        }
    }
}
