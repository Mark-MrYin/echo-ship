using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;

public static class BuildPrototype
{
    private const string Scene = "Assets/回声号.unity";
    private const string Art = "Assets/Art/";
    private static readonly string[] ModelNames = { "BridgeDesk", "Seat", "AccessTerminal", "PowerTerminal", "Camera", "CrewSuit",
        "FacelessHunter", "Hunter", "Broadcast", "CardReader", "StunDevice", "PulseTurretMount", "PulseTurretHead", "ContainmentPodA", "ContainmentPodB", "CargoRack",
        "CrewBench", "PowerCabinet", "CaptainPanel", "EscapeSeat", "CrewLocker", "ModuleCabinet", "EscapeConsole", "StunCharger",
        "PowerModule", "SampleIsolation", "ClonePod" };

    [MenuItem("回声号/生成或刷新原型场景")]
    public static void MakeScene()
    {
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        var ship = new GameObject("回声号 / 玩法原型").AddComponent<EchoPrototype>();
        ship.shipGeometry = AssetDatabase.LoadAssetAtPath<TextAsset>("Assets/EchoShip.bytes");
        if (ship.shipGeometry == null) throw new InvalidOperationException("Map geometry was not imported.");
        ship.surfaceShader = Shader.Find("Standard");
        ship.overlayShader = Shader.Find("Unlit/Color");
        AssignArtwork(ship);
        EditorSceneManager.SaveScene(ship.gameObject.scene, Scene);
        EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(Scene, true) };
        PlayerSettings.productName = "失控航域 · 回声号";
        PlayerSettings.companyName = "回声号项目组";
        PlayerSettings.fullScreenMode = FullScreenMode.Windowed;
        PlayerSettings.defaultScreenWidth = 1366;
        PlayerSettings.defaultScreenHeight = 768;
        PlayerSettings.resizableWindow = true;
        PlayerSettings.runInBackground = true;
        PlayerSettings.colorSpace = ColorSpace.Linear;
        AssetDatabase.SaveAssets();
    }

    [MenuItem("回声号/打包 Windows 试玩版")]
    public static void Build()
    {
        if (!File.Exists(Scene)) MakeScene();
        else
        {
            var scene = EditorSceneManager.OpenScene(Scene);
            var ship = UnityEngine.Object.FindObjectOfType<EchoPrototype>();
            if (ship == null) throw new InvalidOperationException("EchoPrototype is missing from the scene.");
            AssignArtwork(ship);
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
        }
        string[] args = Environment.GetCommandLineArgs();
        int outputArg = Array.IndexOf(args, "-echo-build-output");
        string output = outputArg >= 0 && outputArg + 1 < args.Length ? args[outputArg + 1] : "试玩版_当前/失控航域.exe";
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(output)));
        var result = BuildPipeline.BuildPlayer(new[] { Scene }, output,
            BuildTarget.StandaloneWindows64, BuildOptions.None);
        if (result.summary.result != BuildResult.Succeeded)
            throw new InvalidOperationException("Windows build failed: " + result.summary.result);
        File.Copy("Assets/Resources/EchoMenus/NotoSans-OFL.txt",
            Path.Combine(Path.GetDirectoryName(Path.GetFullPath(output)), "NotoSans-OFL.txt"), true);
    }

    private static void AssignArtwork(EchoPrototype target)
    {
        target.hidingLockerShell = LoadRequired<TextAsset>(Art + "HidingLockerShell.bytes");
        target.hidingLockerFrame = LoadRequired<TextAsset>(Art + "HidingLockerFrame.bytes");
        target.hidingLockerFace = LoadRequired<TextAsset>(Art + "HidingLockerFace.bytes");
        target.hidingLockerDoor = LoadRequired<TextAsset>(Art + "HidingLockerDoor.bytes");
        target.hidingLockerRightFace = LoadRequired<TextAsset>(Art + "HidingLockerRightFace.bytes");
        target.hidingLockerRightDoor = LoadRequired<TextAsset>(Art + "HidingLockerRightDoor.bytes");
        target.artworkModels = Array.ConvertAll(ModelNames, name => LoadRequired<TextAsset>(Art + name + ".bytes"));
        target.crewMotionData = LoadRequired<TextAsset>(Art + "CrewMotion.bytes");
        target.hunterRigData = LoadRequired<TextAsset>(Art + "FacelessHunterRig.bytes");
        target.gearMotionData = LoadRequired<TextAsset>(Art + "GearMotion.bytes");
        target.pulseTurretAnchors = LoadRequired<TextAsset>(Art + "PulseTurretAnchors.bytes");
        target.commonKitGeometry = LoadRequired<TextAsset>(Art + "EchoCommonKit.bytes");
        target.commonKitMaterials = Array.ConvertAll(new[] { "KitBulkhead", "KitInsideCorner", "KitHatchInsert", "KitDoorFrame", "KitCeilingLight" }, name =>
        {
            Material material = ApplyTextureSet(name);
            material.color = new Color(.64f, .66f, .68f);
            EditorUtility.SetDirty(material);
            return material;
        });
        target.deckArtMaterial = ApplyTextureSet("Deck");
        target.suitArtMaterial = ApplyTextureSet("Suit");
        target.hunterArtMaterial = ApplyTextureSet("FacelessHunter");
        target.quadrupedArtMaterial = ApplyTextureSet("Hunter");
        target.equipmentArtMaterial = ApplyTextureSet("Equipment");
        target.containmentPodAMaterial = ApplyTextureSet("ContainmentPodA");
        target.containmentPodBMaterial = ApplyTextureSet("ContainmentPodB");
        target.cargoRackMaterial = ApplyEmissiveTextureSet("CargoRack", new Color(.06f, .42f, .47f));
        target.cargoRackMaterial.color = new Color(.83f, .85f, .87f);
        target.cargoRackMaterial.SetFloat("_BumpScale", .22f);
        target.cargoRackMaterial.SetFloat("_GlossMapScale", .69f);
        target.crewBenchMaterial = ApplyTextureSet("CrewBench", .33f);
        target.powerCabinetMaterial = ApplyTextureSet("PowerCabinet", .32f);
        target.captainPanelMaterial = ApplyTextureSet("CaptainPanel", .32f);
        target.escapeSeatMaterial = ApplyTextureSet("EscapeSeat", .36f);
        target.crewLockerMaterial = ApplyUtilityTextureSet("CrewLocker");
        target.moduleCabinetMaterial = ApplyUtilityTextureSet("ModuleCabinet");
        target.escapeConsoleMaterial = ApplyUtilityTextureSet("EscapeConsole");
        target.stunChargerMaterial = ApplyUtilityTextureSet("StunCharger");
        target.powerModuleMaterial = ApplyReviewedTextureSet("PowerModule");
        target.sampleIsolationMaterial = ApplyReviewedTextureSet("SampleIsolation");
        var hardwareFinishes = BuildEquipmentFinishes();
        target.sampleIsolationStandModel = ImportEquipmentHardware("SampleIsolationStand", hardwareFinishes);
        target.moduleRailFixedModel = ImportEquipmentHardware("ModuleRailFixed", hardwareFinishes);
        target.moduleRailCarriageModel = ImportEquipmentHardware("ModuleRailCarriage", hardwareFinishes);
        target.moduleDockModel = ImportEquipmentHardware("ModuleDock", hardwareFinishes);
        target.captainStandModel = ImportEquipmentHardware("CaptainPanelStand", hardwareFinishes);
        target.readerStandModel = ImportEquipmentHardware("BridgeReaderStand", hardwareFinishes);
        target.clonePodMaterial = ApplyReviewedTextureSet("ClonePod");
        string arcPath = Art + "StunArc.mat";
        target.stunArcMaterial = AssetDatabase.LoadAssetAtPath<Material>(arcPath);
        if (target.stunArcMaterial == null)
        {
            target.stunArcMaterial = new Material(Shader.Find("Echo/Stun Arc"));
            AssetDatabase.CreateAsset(target.stunArcMaterial, arcPath);
        }
        target.stunArcMaterial.mainTexture = ConfigureTexture("StunArc", TextureImporterType.Default, true, false);
        EditorUtility.SetDirty(target.stunArcMaterial);
        target.broadcastArtMaterial = ApplyEmissiveTextureSet("Broadcast", new Color(.08f, .34f, .46f));
        target.pulseTurretArtMaterial = ApplyEmissiveTextureSet("PulseTurret", new Color(.08f, .65f, .81f));
        AssetDatabase.SaveAssets();
    }

    private static Material ApplyUtilityTextureSet(string name)
    {
        Material material = ApplyTextureSet(name, .30f);
        material.color = new Color(.81f, .82f, .83f);
        material.SetFloat("_GlossMapScale", .72f);
        EditorUtility.SetDirty(material);
        return material;
    }

    private static Material ApplyReviewedTextureSet(string name)
    {
        Material material = ApplyEmissiveTextureSet(name, new Color(.045f, .31f, .35f));
        material.SetFloat("_BumpScale", .32f);
        material.SetFloat("_GlossMapScale", .72f);
        EditorUtility.SetDirty(material);
        return material;
    }

    private static Dictionary<string, Material> BuildEquipmentFinishes()
    {
        var finishes = new (string name, Color color, float metal, float smooth, Color emission)[]
        {
            ("IS_Anthracite", new Color(.16f, .19f, .21f), .52f, .60f, Color.black),
            ("IS_Alloy", new Color(.29f, .33f, .35f), .68f, .66f, Color.black),
            ("IS_Ceramic", new Color(.62f, .63f, .59f), .19f, .61f, Color.black),
            ("IS_Nickel", new Color(.43f, .47f, .49f), .77f, .73f, Color.black),
            ("IS_Recess", new Color(.068f, .081f, .095f), .15f, .47f, Color.black),
            ("IS_Cyan", new Color(.14f, .62f, .65f), .18f, .69f, new Color(.06f, .35f, .37f)),
            ("IS_Amber", new Color(.73f, .38f, .08f), .22f, .60f, new Color(.42f, .15f, .015f)),
        };
        var materials = new Dictionary<string, Material>();
        foreach (var (name, color, metal, smooth, emission) in finishes)
        {
            string materialPath = Art + name + ".mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(materialPath);
            if (material == null)
            {
                material = new Material(Shader.Find("Standard"));
                AssetDatabase.CreateAsset(material, materialPath);
            }
            material.color = color;
            material.SetFloat("_Metallic", metal);
            material.SetFloat("_Glossiness", smooth);
            if (emission != Color.black)
            {
                material.EnableKeyword("_EMISSION");
                material.SetColor("_EmissionColor", emission);
            }
            EditorUtility.SetDirty(material);
            materials.Add(name, material);
        }
        return materials;
    }

    private static GameObject ImportEquipmentHardware(string model, Dictionary<string, Material> finishes)
    {
        string path = Art + model + ".fbx";
        var importer = (ModelImporter)AssetImporter.GetAtPath(path);
        if (importer == null) throw new FileNotFoundException(path);
        var remaps = importer.GetExternalObjectMap();
        bool changed = false;
        foreach (var finish in finishes)
        {
            string name = finish.Key;
            Material material = finish.Value;
            var id = new AssetImporter.SourceAssetIdentifier(typeof(Material), name);
            if (remaps.TryGetValue(id, out UnityEngine.Object current) && current == material) continue;
            importer.AddRemap(id, material);
            changed = true;
        }
        if (changed) importer.SaveAndReimport();
        return LoadRequired<GameObject>(path);
    }

    private static Material ApplyEmissiveTextureSet(string name, Color emission)
    {
        Material material = ApplyTextureSet(name);
        material.SetTexture("_EmissionMap", ConfigureTexture(name + "_Emission", TextureImporterType.Default, false, false));
        material.SetColor("_EmissionColor", emission);
        material.EnableKeyword("_EMISSION");
        EditorUtility.SetDirty(material);
        return material;
    }

    private static Material ApplyTextureSet(string name, float normalStrength = .7f)
    {
        string path = Art + name + ".mat";
        var material = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (material == null)
        {
            material = new Material(Shader.Find("Standard"));
            AssetDatabase.CreateAsset(material, path);
        }
        material.color = Color.white;
        material.mainTexture = ConfigureTexture(name + "_Color", TextureImporterType.Default, true, false);
        material.SetTexture("_BumpMap", ConfigureTexture(name + "_Normal", TextureImporterType.NormalMap, false, false));
        material.SetTexture("_MetallicGlossMap", ConfigureTexture(name + "_Metallic", TextureImporterType.Default, false, true));
        material.SetFloat("_GlossMapScale", .87f);
        material.SetFloat("_BumpScale", normalStrength);
        material.EnableKeyword("_NORMALMAP");
        material.EnableKeyword("_METALLICGLOSSMAP");
        EditorUtility.SetDirty(material);
        return material;
    }

    private static Texture2D ConfigureTexture(string name, TextureImporterType type, bool srgb, bool alpha)
    {
        string path = Art + name + ".png";
        if (!(AssetImporter.GetAtPath(path) is TextureImporter importer)) throw new FileNotFoundException(path);
        TextureImporterAlphaSource source = alpha ? TextureImporterAlphaSource.FromInput : TextureImporterAlphaSource.None;
        if (importer.maxTextureSize != 2048 || importer.textureType != type || importer.sRGBTexture != srgb ||
            importer.textureCompression != TextureImporterCompression.CompressedHQ || importer.alphaSource != source ||
            importer.anisoLevel != 8 || importer.filterMode != FilterMode.Trilinear || !importer.mipmapEnabled)
        {
            importer.textureType = type;
            importer.sRGBTexture = srgb;
            importer.maxTextureSize = 2048;
            importer.textureCompression = TextureImporterCompression.CompressedHQ;
            importer.alphaSource = source;
            importer.alphaIsTransparency = false;
            importer.filterMode = FilterMode.Trilinear;
            importer.anisoLevel = 8;
            importer.mipmapEnabled = true;
            importer.SaveAndReimport();
        }
        return LoadRequired<Texture2D>(path);
    }

    private static T LoadRequired<T>(string path) where T : UnityEngine.Object =>
        AssetDatabase.LoadAssetAtPath<T>(path) ?? throw new FileNotFoundException(path);
}
