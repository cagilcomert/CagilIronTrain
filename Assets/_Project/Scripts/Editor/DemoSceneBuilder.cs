using IronCaravan.Runtime;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace IronCaravan.EditorTools
{
    /// <summary>
    /// Iron Caravan / Build Demo Scene: builds every asset the game needs (wagon prefabs, wagon and
    /// cargo definitions, town and bandit wave definitions, materials) and a complete playable scene: desert loop
    /// line with two side lines, four trading towns, scenery, lighting, chase camera, game manager and UI.
    /// Safe to run again: assets are overwritten, the scene is rebuilt from scratch.
    /// </summary>
    public static class DemoSceneBuilder
    {
        private const string ModelDir = "Assets/_Project/Art/KenneyTrainKit/Models/";
        private const string MaterialDir = "Assets/_Project/Art/Materials/";
        private const string PrefabDir = "Assets/_Project/Prefabs/";
        private const string WagonPrefabDir = "Assets/_Project/Prefabs/Wagons/";
        private const string RunSettingsPath = "Assets/_Project/Data/RunSettings.asset";
        private const string DataDir = "Assets/_Project/Data/";
        private const string CargoDir = "Assets/_Project/Data/Cargo/";
        private const string ScenePath = "Assets/_Project/Scenes/IronCaravanDemo.unity";

        private const float RailHeight = 0.1f;    // top of Kenney railroad pieces
        private const float RailPieceLength = 4f; // railroad-straight spans z 0..4
        private const float WagonGap = 0.35f;
        private const float TrackRx = 62f, TrackRz = 36f;
        private const int TrackPoints = 72;
        private const float TrackStart = 270f;    // angle of waypoint 0: the first town, so no side line crosses the seam
        private const int BranchWaypoints = 14;
        private const string StationDir = "Assets/_Project/Data/Stations/";
        private const string WaveDir = "Assets/_Project/Data/Waves/";

        private struct BranchSpec
        {
            public string Name;
            public float From, To; // angles where the side line leaves and joins the loop, multiples of 5
            public float Reach;    // how long it keeps the direction of the loop at both ends, share of its span
            public float Speed;    // share of the normal top speed its rails allow

            public BranchSpec(string name, float from, float to, float reach, float speed) { Name = name; From = from; To = to; Reach = reach; Speed = speed; }
        }

        // In order along the loop from TrackStart. The first has old, slow rails, so it only pays off
        // when a storm sits on the main line; the second is a real shortcut, closed until the canyon puzzle is solved.
        private static readonly BranchSpec[] Branches =
        {
            new BranchSpec("Oasis Line", 300f, 30f, 0.3f, 0.75f), // past Dustwater
            new BranchSpec("Canyon Line", 120f, 220f, 0.2f, 1f), // past Saltmarsh
        };

        /// <summary>One bandit wave: riders, seconds between them, seconds before the wave starts.</summary>
        private static readonly (int Count, float Interval, float Delay)[] Waves = { (2, 0.5f, 0f), (3, 0.4f, 2f) };

        private static readonly System.Collections.Generic.List<Vector3> _branchPoints = new System.Collections.Generic.List<Vector3>();

        private struct WagonSpec
        {
            public string Model, Name;
            public WagonKind Kind;
            public float Mass;
            public int Capacity;

            public WagonSpec(string model, string name, WagonKind kind, float mass, int capacity)
            {
                Model = model; Name = name; Kind = kind; Mass = mass; Capacity = capacity;
            }
        }

        // The first two start on the train; the rest are sold one by one at the trading posts.
        private static readonly WagonSpec[] Wagons =
        {
            new WagonSpec("train-carriage-coal", "Coal Hopper", WagonKind.Cargo, 14f, 30),
            new WagonSpec("train-carriage-lumber", "Lumber Flat", WagonKind.Cargo, 10f, 20),
            new WagonSpec("train-carriage-container-red", "Red Container", WagonKind.Cargo, 12f, 25),
            new WagonSpec("train-carriage-tank", "Tanker", WagonKind.Tanker, 18f, 30),
            new WagonSpec("train-carriage-container-blue", "Blue Container", WagonKind.Cargo, 12f, 25),
            new WagonSpec("train-carriage-box", "Armored Box", WagonKind.Armored, 22f, 10),
            new WagonSpec("train-carriage-flatbed-wood", "Timber Flat", WagonKind.Cargo, 10f, 30),
        };
        private const int StartingWagonCount = 2;

        private struct CargoSpec
        {
            public string Name;
            public int Price, Rarity;
            public float Weight;

            public CargoSpec(string name, int price, float weight, int rarity)
            {
                Name = name; Price = price; Weight = weight; Rarity = rarity;
            }
        }

        private static readonly CargoSpec[] Cargo =
        {
            new CargoSpec("Coal", 14, 2f, 0),
            new CargoSpec("Timber", 18, 1.5f, 0),
            new CargoSpec("Grain", 12, 1f, 1),
            new CargoSpec("Salt", 22, 1f, 1),
            new CargoSpec("Lamp Oil", 40, 2f, 2),
            new CargoSpec("Copper", 55, 2f, 2),
            new CargoSpec("Machinery", 120, 3f, 3),
            new CargoSpec("Spice", 95, 0.5f, 4),
        };
        private const int Coal = 0, Timber = 1, Grain = 2, Salt = 3, Oil = 4, Copper = 5, Machinery = 6, Spice = 7;

        private struct TownSpec
        {
            public string Name;
            public float Angle; // degrees around the loop, 270 = nearest the start camera
            public int[] Produces, Demands;
            public Color Roof;
        }

        private static readonly TownSpec[] Towns =
        {
            new TownSpec { Name = "Ironhold", Angle = 270f, Produces = new[] { Coal, Machinery }, Demands = new[] { Grain, Spice }, Roof = new Color(0.55f, 0.2f, 0.15f) },
            new TownSpec { Name = "Dustwater", Angle = 345f, Produces = new[] { Oil, Spice }, Demands = new[] { Coal, Timber }, Roof = new Color(0.2f, 0.35f, 0.55f) },
            new TownSpec { Name = "Copper Ridge", Angle = 90f, Produces = new[] { Copper, Timber }, Demands = new[] { Oil, Salt }, Roof = new Color(0.25f, 0.45f, 0.25f) },
            new TownSpec { Name = "Saltmarsh", Angle = 190f, Produces = new[] { Salt, Grain }, Demands = new[] { Copper, Machinery }, Roof = new Color(0.5f, 0.45f, 0.4f) },
        };

        private static Material _sand, _rock, _rockDark, _mountain, _wood, _woodDark, _stone, _plaster, _metal, _leaf, _leafDark, _cactus, _lamp, _water, _person, _vip;

        [MenuItem("Iron Caravan/Build Demo Scene")]
        public static void Build()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            EnsureFolder("Assets/_Project/Art", "Materials");
            EnsureFolder("Assets/_Project/Data", "Cargo");
            EnsureFolder("Assets/_Project/Data", "Stations");
            EnsureFolder("Assets/_Project/Data", "Waves");

            var definitions = new WagonDefinition[Wagons.Length];
            MakeWagonBases();
            float wagonLength = 0f;
            for (int i = 0; i < Wagons.Length; i++)
            {
                var spec = Wagons[i];
                var prefab = MakeModelPrefab(spec.Model, WagonPrefabDir + spec.Model + ".prefab", out float length, WagonBasePath(spec.Kind));
                if (prefab == null) return;
                wagonLength = Mathf.Max(wagonLength, length);
                definitions[i] = MakeDefinition(i + 1, spec, prefab);
            }

            var cargo = new CargoDefinition[Cargo.Length];
            for (int i = 0; i < Cargo.Length; i++) cargo[i] = MakeCargo(i, Cargo[i]);

            var locoPrefab = MakeModelPrefab("train-locomotive-a", PrefabDir + "Locomotive.prefab", out float locoLength);
            var railModel = AssetDatabase.LoadAssetAtPath<GameObject>(ModelDir + "railroad-straight.fbx");
            if (locoPrefab == null || railModel == null)
            {
                Debug.LogError("[Iron Caravan] Kenney models missing under " + ModelDir);
                return;
            }
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);

            EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);
            Random.InitState(1871);
            MakeMaterials();
            // NewScene unloads unused assets, which kills the instances created above.
            // Load them back from disk so the scene references the imported assets.
            for (int i = 0; i < Wagons.Length; i++)
                definitions[i] = AssetDatabase.LoadAssetAtPath<WagonDefinition>(WagonDefinitionPath(Wagons[i]));
            for (int i = 0; i < Cargo.Length; i++)
                cargo[i] = AssetDatabase.LoadAssetAtPath<CargoDefinition>(CargoPath(Cargo[i]));
            for (int i = 0; i < definitions.Length; i++)
                if (definitions[i] == null) { Debug.LogError("[Iron Caravan] Wagon definition failed to load: " + WagonDefinitionPath(Wagons[i])); return; }
            for (int i = 0; i < cargo.Length; i++)
                if (cargo[i] == null) { Debug.LogError("[Iron Caravan] Cargo definition failed to load: " + CargoPath(Cargo[i])); return; }

            var world = new GameObject("World").transform;
            var ground = GameObject.CreatePrimitive(PrimitiveType.Plane);
            ground.name = "Ground";
            ground.transform.SetParent(world, false);
            ground.transform.localScale = new Vector3(60f, 1f, 60f);
            ground.GetComponent<Renderer>().sharedMaterial = _sand;
            MakeStatic(ground);

            var track = BuildTrack(railModel, world);

            // Locomotive and train.
            var locoGo = new GameObject("Locomotive");
            var locomotive = locoGo.AddComponent<LocomotiveController>();
            var locoView = (GameObject)PrefabUtility.InstantiatePrefab(locoPrefab, locoGo.transform);
            locoView.transform.localPosition = new Vector3(0f, RailHeight, 0f);
            Set(locomotive, so =>
            {
                so.FindProperty("track").objectReferenceValue = track;
                so.FindProperty("maxSpeed").floatValue = 12f;
            });

            var smoke = MakeMaterial("Smoke", "Universal Render Pipeline/Particles/Unlit", new Color(0.85f, 0.82f, 0.78f, 0.55f), transparent: true);
            var fx = locoGo.AddComponent<LocomotiveFx>();
            Set(fx, so =>
            {
                so.FindProperty("locomotive").objectReferenceValue = locomotive;
                so.FindProperty("smokeMaterial").objectReferenceValue = smoke;
                so.FindProperty("chimneyLocalPosition").vector3Value = new Vector3(0f, 1.85f, locoLength * 0.3f);
            });

            var trainGo = new GameObject("Train");
            var train = trainGo.AddComponent<TrainFollowView>();
            Set(train, so =>
            {
                so.FindProperty("locomotive").objectReferenceValue = locomotive;
                so.FindProperty("track").objectReferenceValue = track;
                so.FindProperty("spacing").floatValue = Mathf.Max(wagonLength, locoLength) + WagonGap;
                so.FindProperty("maxWagons").intValue = Wagons.Length + 1;
                var start = so.FindProperty("startingWagons");
                start.arraySize = StartingWagonCount;
                for (int i = 0; i < StartingWagonCount; i++) start.GetArrayElementAtIndex(i).objectReferenceValue = definitions[i];
                var upgrades = so.FindProperty("upgradeWagons");
                upgrades.arraySize = Wagons.Length - StartingWagonCount;
                for (int i = StartingWagonCount; i < Wagons.Length; i++)
                    upgrades.GetArrayElementAtIndex(i - StartingWagonCount).objectReferenceValue = definitions[i];
            });

            // Towns.
            var stationRoot = new GameObject("Stations").transform;
            var stations = new StationMarker[Towns.Length];
            var towns = new StationDefinition[Towns.Length];
            for (int i = 0; i < Towns.Length; i++) towns[i] = MakeStation(i, Towns[i], cargo);
            for (int i = 0; i < Towns.Length; i++) stations[i] = BuildStation(Towns[i], towns[i], track, stationRoot);

            BuildScenery(world, stations);

            // Systems.
            var systems = new GameObject("Systems");
            var recorder = systems.AddComponent<TimeCompassRecorder>();
            Set(recorder, so =>
            {
                so.FindProperty("locomotive").objectReferenceValue = locomotive;
                so.FindProperty("train").objectReferenceValue = train;
            });
            var telegraph = systems.AddComponent<TelegraphFeed>();

            var waves = MakeWaves(MakeBanditPrefab());
            var bandits = systems.AddComponent<BanditRaid>();
            Set(bandits, so =>
            {
                so.FindProperty("track").objectReferenceValue = track;
                so.FindProperty("train").objectReferenceValue = train;
                var list = so.FindProperty("waves");
                list.arraySize = waves.Length;
                for (int i = 0; i < waves.Length; i++) list.GetArrayElementAtIndex(i).objectReferenceValue = waves[i];
            });

            // Light and camera.
            var sun = Object.FindAnyObjectByType<Light>();
            if (sun != null)
            {
                sun.name = "Sun";
                sun.transform.rotation = Quaternion.Euler(38f, -40f, 0f);
                sun.color = new Color(1f, 0.92f, 0.78f);
                sun.intensity = 1.6f;
                sun.shadows = LightShadows.Soft;
            }
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.62f, 0.7f, 0.82f);
            RenderSettings.ambientEquatorColor = new Color(0.72f, 0.64f, 0.52f);
            RenderSettings.ambientGroundColor = new Color(0.36f, 0.3f, 0.24f);

            ChaseCamera rig = null;
            var cam = Camera.main;
            if (cam != null)
            {
                cam.farClipPlane = 900f;
                cam.fieldOfView = 55f;
                cam.clearFlags = CameraClearFlags.Skybox;
                cam.transform.position = new Vector3(0f, 40f, -110f);
                cam.transform.rotation = Quaternion.Euler(20f, 0f, 0f);
                rig = cam.gameObject.AddComponent<ChaseCamera>();
                Set(rig, so =>
                {
                    so.FindProperty("target").objectReferenceValue = locoGo.transform;
                    so.FindProperty("overviewPosition").vector3Value = new Vector3(0f, 115f, -95f);
                    so.FindProperty("orbitRadius").floatValue = 105f;
                    so.FindProperty("orbitHeight").floatValue = 38f;
                });
            }

            // Game and UI.
            var uiGo = new GameObject("UI", typeof(RectTransform));
            var ui = uiGo.AddComponent<GameUI>();

            // Created once with the default numbers; later builds keep whatever the designer changed.
            var settings = LoadOrCreate<RunSettings>(RunSettingsPath);
            var gameGo = new GameObject("Game");
            var game = gameGo.AddComponent<GameManager>();
            Set(game, so =>
            {
                so.FindProperty("locomotive").objectReferenceValue = locomotive;
                so.FindProperty("locomotiveFx").objectReferenceValue = fx;
                so.FindProperty("train").objectReferenceValue = train;
                so.FindProperty("track").objectReferenceValue = track;
                so.FindProperty("compass").objectReferenceValue = recorder;
                so.FindProperty("bandits").objectReferenceValue = bandits;
                so.FindProperty("telegraph").objectReferenceValue = telegraph;
                so.FindProperty("cameraRig").objectReferenceValue = rig;
                so.FindProperty("ui").objectReferenceValue = ui;
                so.FindProperty("sun").objectReferenceValue = sun;
                so.FindProperty("settings").objectReferenceValue = settings;
                so.FindProperty("dayLength").floatValue = 300f;
                so.FindProperty("startGold").intValue = 300;
                so.FindProperty("goalGold").intValue = 4000;
                var st = so.FindProperty("stations");
                st.arraySize = stations.Length;
                for (int i = 0; i < stations.Length; i++) st.GetArrayElementAtIndex(i).objectReferenceValue = stations[i];
                var cg = so.FindProperty("cargo");
                cg.arraySize = cargo.Length;
                for (int i = 0; i < cargo.Length; i++) cg.GetArrayElementAtIndex(i).objectReferenceValue = cargo[i];
            });
            Set(ui, so => so.FindProperty("game").objectReferenceValue = game);

            var scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
            EditorSceneManager.SaveScene(scene, ScenePath);
            AddSceneToBuild(ScenePath);
            Debug.Log("[Iron Caravan] Scene built: " + ScenePath + ". Press Play.");
        }

        // ---- Track ----------------------------------------------------------------------------
        /// <summary>Oval loop of waypoints, Kenney straight rail pieces laid every 4 m along it.</summary>
        private static TrackPath BuildTrack(GameObject railModel, Transform world)
        {
            var trackGo = new GameObject("Track");
            var track = trackGo.AddComponent<TrackPath>();

            var points = new Transform[TrackPoints];
            var wpRoot = new GameObject("Waypoints").transform;
            wpRoot.SetParent(trackGo.transform, false);
            for (int i = 0; i < TrackPoints; i++)
            {
                var wp = new GameObject("WP" + i).transform;
                wp.SetParent(wpRoot, false);
                wp.position = Ellipse(TrackStart + i * 360f / TrackPoints, 1f);
                points[i] = wp;
            }

            // Side lines: a smooth curve that leaves and joins along the direction of the loop.
            _branchPoints.Clear();
            var branchPoints = new Transform[Branches.Length][];
            var branchRails = new GameObject[Branches.Length];
            for (int b = 0; b < Branches.Length; b++)
            {
                var root = new GameObject(Branches[b].Name).transform;
                root.SetParent(trackGo.transform, false);
                var rails = new GameObject("Rails").transform;
                rails.SetParent(root, false);
                branchRails[b] = rails.gameObject;
                branchPoints[b] = new Transform[BranchWaypoints];
                Vector3 previous = BranchCurve(Branches[b], 0f);
                for (int i = 0; i <= BranchWaypoints; i++)
                {
                    var p = BranchCurve(Branches[b], (i + 1f) / (BranchWaypoints + 1f));
                    LayRails(railModel, rails, previous, p);
                    _branchPoints.Add(p);
                    if (i < BranchWaypoints)
                    {
                        var wp = new GameObject("WP" + i).transform;
                        wp.SetParent(root, false);
                        wp.position = p;
                        branchPoints[b][i] = wp;
                    }
                    previous = p;
                }
            }

            Set(track, so =>
            {
                var side = so.FindProperty("branches");
                side.arraySize = Branches.Length;
                for (int b = 0; b < Branches.Length; b++)
                {
                    var item = side.GetArrayElementAtIndex(b);
                    item.FindPropertyRelative("Name").stringValue = Branches[b].Name;
                    item.FindPropertyRelative("Speed").floatValue = Branches[b].Speed;
                    item.FindPropertyRelative("From").intValue = PointIndex(Branches[b].From);
                    item.FindPropertyRelative("To").intValue = PointIndex(Branches[b].To);
                    item.FindPropertyRelative("Rails").objectReferenceValue = branchRails[b];
                    var list = item.FindPropertyRelative("Waypoints");
                    list.arraySize = BranchWaypoints;
                    for (int i = 0; i < BranchWaypoints; i++) list.GetArrayElementAtIndex(i).objectReferenceValue = branchPoints[b][i];
                }
                var arr = so.FindProperty("waypoints");
                arr.arraySize = TrackPoints;
                for (int i = 0; i < TrackPoints; i++) arr.GetArrayElementAtIndex(i).objectReferenceValue = points[i];
                so.FindProperty("loop").boolValue = true;
            });
            track.Rebuild();

            var railRoot = new GameObject("Rails").transform;
            railRoot.SetParent(trackGo.transform, false);
            int pieces = Mathf.CeilToInt(track.Length / RailPieceLength);
            float step = track.Length / pieces;
            for (int i = 0; i < pieces; i++)
            {
                track.Evaluate(i * step, out var pos, out _);
                track.Evaluate((i + 1) * step, out var next, out _);
                var rail = (GameObject)PrefabUtility.InstantiatePrefab(railModel, railRoot);
                rail.transform.position = pos;
                var dir = next - pos;
                if (dir.sqrMagnitude > 0f) rail.transform.rotation = Quaternion.LookRotation(dir);
                rail.transform.localScale = new Vector3(1f, 1f, dir.magnitude / RailPieceLength);
                MakeStatic(rail);
            }

            // Telegraph poles run beside the line on the outside of the loop, except at the towns.
            var poles = new GameObject("TelegraphPoles").transform;
            poles.SetParent(world, false);
            for (int i = 0; i < 48; i++)
            {
                float angle = i * 7.5f + 3f;
                if (NearTown(angle, 20f)) continue;
                var p = Ellipse(angle, 1.11f);
                var pole = Prim(PrimitiveType.Cylinder, "Pole", poles, p + Vector3.up * 2.6f, new Vector3(0.18f, 2.6f, 0.18f), _woodDark);
                Prim(PrimitiveType.Cube, "Bar", pole.transform, new Vector3(0f, 0.85f, 0f), new Vector3(7f, 0.04f, 0.5f), _woodDark);
                pole.transform.rotation = Quaternion.LookRotation(-p.normalized);
            }
            return track;
        }

        private static int PointIndex(float angle) => Mathf.RoundToInt(Mathf.Repeat(angle - TrackStart, 360f) / 360f * TrackPoints);

        /// <summary>Cubic Bezier between two points of the loop, tangent to it at both ends.</summary>
        private static Vector3 BranchCurve(BranchSpec branch, float t)
        {
            Vector3 a = Ellipse(branch.From, 1f), d = Ellipse(branch.To, 1f);
            float reach = Vector3.Distance(a, d) * branch.Reach;
            Vector3 b = a + (Ellipse(branch.From + 1f, 1f) - a).normalized * reach;
            Vector3 c = d - (d - Ellipse(branch.To - 1f, 1f)).normalized * reach;
            float u = 1f - t;
            return u * u * u * a + 3f * u * u * t * b + 3f * u * t * t * c + t * t * t * d;
        }

        private static void LayRails(GameObject railModel, Transform parent, Vector3 from, Vector3 to)
        {
            var dir = to - from;
            if (dir.sqrMagnitude < 1e-6f) return;
            var rail = (GameObject)PrefabUtility.InstantiatePrefab(railModel, parent);
            rail.transform.position = from;
            rail.transform.rotation = Quaternion.LookRotation(dir);
            rail.transform.localScale = new Vector3(1f, 1f, dir.magnitude / RailPieceLength);
        }

        private static bool NearTown(float angle, float degrees)
        {
            for (int i = 0; i < Towns.Length; i++)
                if (Mathf.Abs(Mathf.DeltaAngle(angle, Towns[i].Angle)) < degrees) return true;
            return false;
        }

        private static Vector3 Ellipse(float degrees, float scale)
        {
            float a = degrees * Mathf.Deg2Rad;
            return new Vector3(Mathf.Cos(a) * TrackRx * scale, 0f, Mathf.Sin(a) * TrackRz * scale);
        }

        /// <summary>How far a point is from the centre, in "loop radii" (1 = on the rails).</summary>
        private static float LoopRadius(Vector3 p)
        {
            float x = p.x / TrackRx, z = p.z / TrackRz;
            return Mathf.Sqrt(x * x + z * z);
        }

        // ---- Stations -------------------------------------------------------------------------
        private static StationMarker BuildStation(TownSpec town, StationDefinition definition, TrackPath track, Transform parent)
        {
            float distance = track.ClosestDistance(Ellipse(town.Angle, 1f));
            track.Evaluate(distance, out var pos, out var forward);

            var root = new GameObject(town.Name).transform;
            root.SetParent(parent, false);
            root.position = pos;
            root.rotation = Quaternion.LookRotation(forward);
            float side = Vector3.Dot(root.right, new Vector3(pos.x, 0f, pos.z)) >= 0f ? 1f : -1f; // build on the outside

            var roof = MakeMaterial("Roof_" + town.Name.Replace(" ", ""), null, town.Roof);

            // Platform, canopy, building.
            Prim(PrimitiveType.Cube, "Platform", root, new Vector3(side * 3.4f, 0.3f, 0f), new Vector3(3.6f, 0.6f, 22f), _stone);
            Prim(PrimitiveType.Cube, "Edge", root, new Vector3(side * 1.65f, 0.61f, 0f), new Vector3(0.12f, 0.03f, 22f), _lamp);
            for (int i = -2; i <= 2; i++)
                Prim(PrimitiveType.Cylinder, "Post", root, new Vector3(side * 4.4f, 2.1f, i * 4.5f), new Vector3(0.18f, 1.5f, 0.18f), _woodDark);
            var canopy = Prim(PrimitiveType.Cube, "Canopy", root, new Vector3(side * 3.6f, 3.7f, 0f), new Vector3(3.8f, 0.15f, 20f), roof);
            canopy.transform.localRotation = Quaternion.Euler(0f, 0f, side * -8f);

            var house = Prim(PrimitiveType.Cube, "StationHouse", root, new Vector3(side * 9f, 2.5f, -3f), new Vector3(6f, 5f, 10f), _plaster);
            Prim(PrimitiveType.Cube, "Trim", house.transform, new Vector3(0f, 0.52f, 0f), new Vector3(1.05f, 0.04f, 1.04f), _woodDark);
            var houseRoof = Prim(PrimitiveType.Cube, "Roof", root, new Vector3(side * 9f, 5f, -3f), new Vector3(4.4f, 4.4f, 10.6f), roof);
            houseRoof.transform.localRotation = Quaternion.Euler(0f, 0f, 45f);
            for (int w = -1; w <= 1; w++)
                Prim(PrimitiveType.Cube, "Window", root, new Vector3(side * 5.98f, 2.6f, -3f + w * 3f), new Vector3(0.05f, 1.4f, 1.1f), _lamp);
            Prim(PrimitiveType.Cube, "Door", root, new Vector3(side * 5.98f, 1.2f, 0.9f), new Vector3(0.05f, 2.4f, 1.3f), _woodDark);

            // Water tower behind the platform.
            var towerPos = new Vector3(side * 10f, 0f, 8f);
            for (int i = 0; i < 4; i++)
            {
                float ox = (i % 2 == 0 ? -1f : 1f) * 1.1f, oz = (i < 2 ? -1f : 1f) * 1.1f;
                Prim(PrimitiveType.Cylinder, "Leg", root, towerPos + new Vector3(ox, 2.5f, oz), new Vector3(0.25f, 2.5f, 0.25f), _woodDark);
            }
            Prim(PrimitiveType.Cylinder, "Tank", root, towerPos + new Vector3(0f, 6.3f, 0f), new Vector3(3.4f, 1.6f, 3.4f), _wood);
            Prim(PrimitiveType.Cylinder, "TankRoof", root, towerPos + new Vector3(0f, 8.05f, 0f), new Vector3(3.8f, 0.15f, 3.8f), roof);

            // Crates stacked at the end of the platform.
            for (int i = 0; i < 5; i++)
            {
                var crate = Prim(PrimitiveType.Cube, "Crate", root, new Vector3(side * (4.5f - (i % 2) * 0.9f), 1f + 0.8f * (i / 4), 7.5f + (i % 3) * 0.9f), Vector3.one * 0.8f, _wood);
                crate.transform.localRotation = Quaternion.Euler(0f, Random.Range(-12f, 12f), 0f);
            }

            // Name board under the canopy, readable from both sides.
            Prim(PrimitiveType.Cube, "NameBoard", root, new Vector3(side * 3.4f, 4.6f, 0f), new Vector3(0.12f, 1f, 6.2f), _woodDark);
            Prim(PrimitiveType.Cylinder, "BoardPost", root, new Vector3(side * 3.4f, 4.15f, -2.6f), new Vector3(0.08f, 0.45f, 0.08f), _metal);
            Prim(PrimitiveType.Cylinder, "BoardPost", root, new Vector3(side * 3.4f, 4.15f, 2.6f), new Vector3(0.08f, 0.45f, 0.08f), _metal);
            Sign(root, town.Name, new Vector3(side * 3.33f, 4.6f, 0f), Quaternion.Euler(0f, side * 90f, 0f));
            Sign(root, town.Name, new Vector3(side * 3.47f, 4.6f, 0f), Quaternion.Euler(0f, side * -90f, 0f));

            // Signal lamp at the platform head.
            const float signalZ = 12.5f;
            Prim(PrimitiveType.Cylinder, "SignalPost", root, new Vector3(side * 2.2f, 2f, signalZ), new Vector3(0.15f, 2f, 0.15f), _metal);
            Prim(PrimitiveType.Cube, "SignalHead", root, new Vector3(side * 2.2f, 4.1f, signalZ), new Vector3(0.6f, 0.9f, 0.4f), _metal);
            var lamp = Prim(PrimitiveType.Sphere, "Lamp", root, new Vector3(side * 2.2f, 4.2f, signalZ - 0.22f), Vector3.one * 0.38f, _lamp);
            SetStatic(lamp, false);

            // Waiting passengers (one in four wears the red VIP coat).
            var figures = new GameObject[8];
            for (int i = 0; i < figures.Length; i++)
            {
                var person = new GameObject("Passenger" + i).transform;
                person.SetParent(root, false);
                person.localPosition = new Vector3(side * (2.6f + (i % 2) * 0.9f), 0.6f, -7.5f + i * 1.9f);
                person.localRotation = Quaternion.Euler(0f, side * -90f + Random.Range(-25f, 25f), 0f);
                Prim(PrimitiveType.Capsule, "Body", person, new Vector3(0f, 0.55f, 0f), new Vector3(0.45f, 0.55f, 0.45f), i % 4 == 3 ? _vip : _person);
                Prim(PrimitiveType.Sphere, "Head", person, new Vector3(0f, 1.3f, 0f), Vector3.one * 0.32f, _plaster);
                Prim(PrimitiveType.Cylinder, "Hat", person, new Vector3(0f, 1.48f, 0f), new Vector3(0.36f, 0.06f, 0.36f), _woodDark);
                foreach (Transform part in person) SetStatic(part.gameObject, false);
                figures[i] = person.gameObject;
            }

            var marker = root.gameObject.AddComponent<StationMarker>();
            Set(marker, so =>
            {
                so.FindProperty("definition").objectReferenceValue = definition;
                so.FindProperty("displayName").stringValue = town.Name;
                var w = so.FindProperty("waitingFigures");
                w.arraySize = figures.Length;
                for (int i = 0; i < figures.Length; i++) w.GetArrayElementAtIndex(i).objectReferenceValue = figures[i];
                so.FindProperty("signalLamp").objectReferenceValue = lamp.GetComponent<Renderer>();
            });
            return marker;
        }

        private static void Fill(SerializedProperty list, int[] indices, CargoDefinition[] cargo)
        {
            list.arraySize = indices.Length;
            for (int i = 0; i < indices.Length; i++) list.GetArrayElementAtIndex(i).objectReferenceValue = cargo[indices[i]];
        }

        private static void Sign(Transform parent, string text, Vector3 position, Quaternion rotation)
        {
            var go = new GameObject("Sign");
            go.transform.SetParent(parent, false);
            go.transform.localPosition = position;
            go.transform.localRotation = rotation;
            var font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            var mesh = go.AddComponent<TextMesh>();
            mesh.text = text.ToUpperInvariant();
            mesh.font = font;
            mesh.fontSize = 64;
            mesh.characterSize = 0.07f;
            mesh.anchor = TextAnchor.MiddleCenter;
            mesh.alignment = TextAlignment.Center;
            mesh.fontStyle = FontStyle.Bold;
            mesh.color = new Color(1f, 0.86f, 0.55f);
            go.GetComponent<MeshRenderer>().sharedMaterial = font.material;
        }

        // ---- Scenery --------------------------------------------------------------------------
        private static void BuildScenery(Transform world, StationMarker[] stations)
        {
            var root = new GameObject("Scenery").transform;
            root.SetParent(world, false);

            // Mountain ring on the horizon.
            for (int i = 0; i < 26; i++)
            {
                float a = i * 360f / 26f + Random.Range(-5f, 5f);
                var p = Ellipse(a, Random.Range(2.6f, 3.3f));
                float h = Random.Range(25f, 60f), w = Random.Range(45f, 80f);
                var m = Prim(PrimitiveType.Sphere, "Mountain", root, p + Vector3.up * h * 0.15f, new Vector3(w, h, w * 0.8f), i % 3 == 0 ? _rockDark : _mountain);
                m.transform.rotation = Quaternion.Euler(0f, Random.Range(0f, 360f), 0f);
            }

            // Mesas and rocks.
            for (int i = 0; i < 9; i++)
            {
                var p = RandomSpot(stations, 1.5f, 2.3f);
                float h = Random.Range(8f, 18f);
                var mesa = Prim(PrimitiveType.Cylinder, "Mesa", root, p + Vector3.up * h * 0.5f, new Vector3(Random.Range(10f, 22f), h * 0.5f, Random.Range(10f, 22f)), _rock);
                mesa.transform.rotation = Quaternion.Euler(0f, Random.Range(0f, 360f), 0f);
                Prim(PrimitiveType.Cylinder, "Cap", mesa.transform, new Vector3(0f, 1f, 0f), new Vector3(1.05f, 0.06f, 1.05f), _rockDark);
            }
            for (int i = 0; i < 70; i++)
            {
                var p = RandomSpot(stations, 0.2f, 2.4f);
                float s = Random.Range(0.6f, 3.2f);
                var rock = Prim(PrimitiveType.Cube, "Rock", root, p + Vector3.up * s * 0.25f, new Vector3(s, s * Random.Range(0.4f, 0.8f), s * Random.Range(0.7f, 1.2f)), i % 4 == 0 ? _rockDark : _rock);
                rock.transform.rotation = Quaternion.Euler(Random.Range(-15f, 15f), Random.Range(0f, 360f), Random.Range(-15f, 15f));
            }

            // Cacti out in the desert.
            for (int i = 0; i < 60; i++)
            {
                var p = RandomSpot(stations, 1.15f, 2.4f);
                float h = Random.Range(1.6f, 3.6f);
                var trunk = Prim(PrimitiveType.Capsule, "Cactus", root, p + Vector3.up * h * 0.5f, new Vector3(0.5f, h * 0.5f, 0.5f), _cactus);
                if (i % 2 == 0) Prim(PrimitiveType.Capsule, "Arm", trunk.transform, new Vector3(0.9f, 0.15f, 0f), new Vector3(0.75f, 0.35f, 0.75f), _cactus);
                trunk.transform.rotation = Quaternion.Euler(0f, Random.Range(0f, 360f), 0f);
            }

            // An oasis with palms inside the loop.
            Prim(PrimitiveType.Cylinder, "Oasis", root, new Vector3(4f, 0.02f, 2f), new Vector3(26f, 0.02f, 14f), _water);
            for (int i = 0; i < 34; i++)
            {
                float a = Random.Range(0f, Mathf.PI * 2f);
                float r = Random.Range(0.6f, 1.3f);
                Tree(root, new Vector3(4f + Mathf.Cos(a) * 17f * r, 0f, 2f + Mathf.Sin(a) * 10f * r), Random.Range(0.8f, 1.4f));
            }
            for (int i = 0; i < 30; i++) Tree(root, RandomSpot(stations, 0.25f, 0.8f), Random.Range(0.7f, 1.2f));
        }

        private static void Tree(Transform parent, Vector3 p, float scale)
        {
            var trunk = Prim(PrimitiveType.Cylinder, "Tree", parent, p + Vector3.up * 1.6f * scale, new Vector3(0.35f, 1.6f, 0.35f) * scale, _woodDark);
            var leaves = Prim(PrimitiveType.Sphere, "Leaves", trunk.transform, new Vector3(0f, 1.25f, 0f), new Vector3(7f, 1.6f, 7f), Random.value > 0.5f ? _leaf : _leafDark);
            leaves.transform.localRotation = Quaternion.Euler(0f, Random.Range(0f, 360f), 0f);
            Prim(PrimitiveType.Sphere, "Top", trunk.transform, new Vector3(0f, 1.8f, 0f), new Vector3(4.5f, 1.1f, 4.5f), _leaf);
        }

        /// <summary>Random ground point between two loop radii, clear of the rails and the towns.</summary>
        private static Vector3 RandomSpot(StationMarker[] stations, float minRadius, float maxRadius)
        {
            for (int attempt = 0; attempt < 40; attempt++)
            {
                var p = Ellipse(Random.Range(0f, 360f), Random.Range(minRadius, maxRadius));
                float r = LoopRadius(p);
                if (r > 0.86f && r < 1.22f) continue;
                bool clear = true;
                foreach (var rail in _branchPoints)
                    if ((rail - p).sqrMagnitude < 6f * 6f) { clear = false; break; }
                for (int i = 0; i < stations.Length && clear; i++)
                    clear = (stations[i].transform.position - p).sqrMagnitude > 26f * 26f;
                if (clear) return p;
            }
            return Ellipse(Random.Range(0f, 360f), maxRadius);
        }

        // ---- Assets ---------------------------------------------------------------------------
        private static void MakeMaterials()
        {
            _sand = MakeMaterial("Sand", null, new Color(0.84f, 0.71f, 0.5f));
            _rock = MakeMaterial("Rock", null, new Color(0.66f, 0.45f, 0.32f));
            _rockDark = MakeMaterial("RockDark", null, new Color(0.47f, 0.31f, 0.23f));
            _mountain = MakeMaterial("Mountain", null, new Color(0.7f, 0.52f, 0.4f));
            _wood = MakeMaterial("Wood", null, new Color(0.62f, 0.43f, 0.26f));
            _woodDark = MakeMaterial("WoodDark", null, new Color(0.3f, 0.2f, 0.13f));
            _stone = MakeMaterial("Stone", null, new Color(0.62f, 0.6f, 0.56f));
            _plaster = MakeMaterial("Plaster", null, new Color(0.93f, 0.86f, 0.72f));
            _metal = MakeMaterial("Metal", null, new Color(0.22f, 0.22f, 0.24f), smoothness: 0.55f, metallic: 0.6f);
            _leaf = MakeMaterial("Leaf", null, new Color(0.36f, 0.58f, 0.25f));
            _leafDark = MakeMaterial("LeafDark", null, new Color(0.22f, 0.43f, 0.2f));
            _cactus = MakeMaterial("Cactus", null, new Color(0.33f, 0.52f, 0.3f));
            _water = MakeMaterial("Water", null, new Color(0.22f, 0.52f, 0.62f), smoothness: 0.9f);
            _person = MakeMaterial("Coat", null, new Color(0.35f, 0.3f, 0.45f));
            _vip = MakeMaterial("CoatVip", null, new Color(0.65f, 0.15f, 0.2f));
            _lamp = MakeMaterial("Lamp", null, new Color(1f, 0.75f, 0.35f), emission: new Color(1f, 0.6f, 0.2f) * 1.5f);
        }

        private static Material MakeMaterial(string name, string shader, Color color, float smoothness = 0.15f, float metallic = 0f, Color? emission = null, bool transparent = false)
        {
            string path = MaterialDir + name + ".mat";
            var target = Shader.Find(shader ?? "Universal Render Pipeline/Lit");
            if (target == null) target = Shader.Find("Standard");
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null)
            {
                mat = new Material(target);
                AssetDatabase.CreateAsset(mat, path);
            }
            else mat.shader = target;

            mat.color = color;
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", color);
            if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", smoothness);
            if (mat.HasProperty("_Metallic")) mat.SetFloat("_Metallic", metallic);
            if (emission.HasValue && mat.HasProperty("_EmissionColor"))
            {
                mat.EnableKeyword("_EMISSION");
                mat.SetColor("_EmissionColor", emission.Value);
                mat.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
            }
            if (transparent && mat.HasProperty("_Surface"))
            {
                mat.SetFloat("_Surface", 1f);
                mat.SetFloat("_Blend", 0f);
                mat.SetOverrideTag("RenderType", "Transparent");
                mat.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
                mat.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
                mat.SetInt("_ZWrite", 0);
                mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                mat.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
            }
            EditorUtility.SetDirty(mat);
            return mat;
        }

        private static string CargoPath(CargoSpec spec) => CargoDir + "Cargo_" + spec.Name.Replace(" ", "") + ".asset";

        private static string WagonDefinitionPath(WagonSpec spec) => DataDir + "Wagon_" + spec.Model + ".asset";

        private static CargoDefinition MakeCargo(int id, CargoSpec spec)
        {
            string path = CargoPath(spec);
            var def = AssetDatabase.LoadAssetAtPath<CargoDefinition>(path);
            if (def == null)
            {
                def = ScriptableObject.CreateInstance<CargoDefinition>();
                AssetDatabase.CreateAsset(def, path);
            }
            Set(def, so =>
            {
                so.FindProperty("id").intValue = id;
                so.FindProperty("displayName").stringValue = spec.Name;
                so.FindProperty("basePrice").intValue = spec.Price;
                so.FindProperty("weight").floatValue = spec.Weight;
                so.FindProperty("rarity").intValue = spec.Rarity;
            });
            EditorUtility.SetDirty(def);
            return def;
        }

        private static StationDefinition MakeStation(int id, TownSpec town, CargoDefinition[] cargo)
        {
            var def = LoadOrCreate<StationDefinition>(StationDir + "Station_" + town.Name.Replace(" ", "") + ".asset");
            Set(def, so =>
            {
                so.FindProperty("stationId").intValue = id;
                so.FindProperty("displayName").stringValue = town.Name;
                so.FindProperty("platformCapacity").intValue = 8;
                Fill(so.FindProperty("produces"), town.Produces, cargo);
                Fill(so.FindProperty("demands"), town.Demands, cargo);
            });
            EditorUtility.SetDirty(def);
            return def;
        }

        private static WaveDefinition[] MakeWaves(GameObject bandit)
        {
            var result = new WaveDefinition[Waves.Length];
            for (int i = 0; i < result.Length; i++)
            {
                var wave = Waves[i];
                result[i] = LoadOrCreate<WaveDefinition>(WaveDir + "Wave_" + (i + 1) + ".asset");
                Set(result[i], so =>
                {
                    so.FindProperty("banditPrefab").objectReferenceValue = bandit;
                    so.FindProperty("count").intValue = wave.Count;
                    so.FindProperty("spawnInterval").floatValue = wave.Interval;
                    so.FindProperty("delayBeforeWave").floatValue = wave.Delay;
                });
                EditorUtility.SetDirty(result[i]);
            }
            return result;
        }

        private static T LoadOrCreate<T>(string path) where T : ScriptableObject
        {
            var asset = AssetDatabase.LoadAssetAtPath<T>(path);
            if (asset != null) return asset;
            asset = ScriptableObject.CreateInstance<T>();
            AssetDatabase.CreateAsset(asset, path);
            return asset;
        }

        /// <summary>A masked rider on a horse, from primitives like the passengers.</summary>
        private static GameObject MakeBanditPrefab()
        {
            var root = new GameObject("Bandit").transform;
            Prim(PrimitiveType.Capsule, "Horse", root, new Vector3(0f, 1.05f, 0f), new Vector3(0.6f, 0.85f, 0.65f), _woodDark).transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            Prim(PrimitiveType.Cube, "Neck", root, new Vector3(0f, 1.6f, 0.75f), new Vector3(0.28f, 0.8f, 0.32f), _woodDark).transform.localRotation = Quaternion.Euler(30f, 0f, 0f);
            Prim(PrimitiveType.Cube, "Muzzle", root, new Vector3(0f, 1.9f, 1.1f), new Vector3(0.26f, 0.28f, 0.6f), _woodDark);
            for (int i = 0; i < 4; i++)
                Prim(PrimitiveType.Cylinder, "Leg", root, new Vector3(i % 2 == 0 ? -0.2f : 0.2f, 0.4f, i < 2 ? -0.55f : 0.55f), new Vector3(0.14f, 0.4f, 0.14f), _woodDark);
            Prim(PrimitiveType.Capsule, "Rider", root, new Vector3(0f, 1.95f, -0.1f), new Vector3(0.45f, 0.5f, 0.4f), _metal);
            Prim(PrimitiveType.Sphere, "Head", root, new Vector3(0f, 2.6f, -0.1f), Vector3.one * 0.34f, _plaster);
            Prim(PrimitiveType.Cube, "Scarf", root, new Vector3(0f, 2.52f, 0.02f), new Vector3(0.36f, 0.16f, 0.28f), _vip);
            Prim(PrimitiveType.Cylinder, "Hat", root, new Vector3(0f, 2.76f, -0.1f), new Vector3(0.62f, 0.04f, 0.62f), _metal);
            Prim(PrimitiveType.Cylinder, "HatTop", root, new Vector3(0f, 2.87f, -0.1f), new Vector3(0.32f, 0.11f, 0.32f), _metal);
            foreach (Transform part in root) SetStatic(part.gameObject, false);

            var prefab = PrefabUtility.SaveAsPrefabAsset(root.gameObject, PrefabDir + "Bandit.prefab");
            Object.DestroyImmediate(root.gameObject);
            return prefab;
        }

        private static string WagonBasePath(WagonKind kind) => PrefabDir + "Wagon_" + kind + ".prefab";

        /// <summary>
        /// Wagon_Base holds what every wagon shares. Wagon_Cargo, Wagon_Tanker and Wagon_Armored are variants of it that
        /// only override numbers, and each finished wagon is a variant of its kind that only adds a model.
        /// </summary>
        private static void MakeWagonBases()
        {
            string basePath = PrefabDir + "Wagon_Base.prefab";
            var root = new GameObject("Wagon_Base");
            var model = new GameObject("Model").transform;
            model.SetParent(root.transform, false);
            Set(root.AddComponent<WagonSway>(), so => so.FindProperty("model").objectReferenceValue = model);
            var basePrefab = PrefabUtility.SaveAsPrefabAsset(root, basePath);
            Object.DestroyImmediate(root);

            MakeWagonKind(basePrefab, WagonKind.Cargo, 1.2f);
            MakeWagonKind(basePrefab, WagonKind.Tanker, 1.8f);  // the load sloshes
            MakeWagonKind(basePrefab, WagonKind.Armored, 0.5f); // too heavy to rock much
        }

        private static void MakeWagonKind(GameObject basePrefab, WagonKind kind, float sway)
        {
            var instance = (GameObject)PrefabUtility.InstantiatePrefab(basePrefab);
            Set(instance.GetComponent<WagonSway>(), so => so.FindProperty("degrees").floatValue = sway);
            PrefabUtility.SaveAsPrefabAsset(instance, WagonBasePath(kind)); // saving an instance makes a variant
            Object.DestroyImmediate(instance);
        }

        /// <summary>
        /// Wraps a model in a root (pivot centred, raised onto the rail) and saves it as a prefab;
        /// with <paramref name="basePath"/> it becomes a variant of that prefab, with the model under its Model child.
        /// </summary>
        private static GameObject MakeModelPrefab(string model, string path, out float length, string basePath = null)
        {
            length = 0f;
            var source = AssetDatabase.LoadAssetAtPath<GameObject>(ModelDir + model + ".fbx");
            if (source == null)
            {
                Debug.LogError("[Iron Caravan] Missing model: " + ModelDir + model + ".fbx");
                return null;
            }

            GameObject root;
            Transform holder;
            if (basePath == null)
            {
                root = new GameObject(model);
                holder = root.transform;
            }
            else
            {
                root = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(basePath));
                root.name = model;
                holder = root.transform.Find("Model");
            }
            var view = (GameObject)PrefabUtility.InstantiatePrefab(source, holder);
            view.transform.localPosition = new Vector3(0f, RailHeight, 0f);

            var renderers = root.GetComponentsInChildren<Renderer>();
            if (renderers.Length > 0)
            {
                var bounds = renderers[0].bounds;
                for (int i = 1; i < renderers.Length; i++) bounds.Encapsulate(renderers[i].bounds);
                length = bounds.size.z;
            }

            var prefab = PrefabUtility.SaveAsPrefabAsset(root, path);
            Object.DestroyImmediate(root);
            return prefab;
        }

        private static WagonDefinition MakeDefinition(int id, in WagonSpec spec, GameObject prefab)
        {
            string path = WagonDefinitionPath(spec);
            var def = AssetDatabase.LoadAssetAtPath<WagonDefinition>(path);
            if (def == null)
            {
                def = ScriptableObject.CreateInstance<WagonDefinition>();
                AssetDatabase.CreateAsset(def, path);
            }

            var so = new SerializedObject(def);
            so.FindProperty("id").intValue = id;
            so.FindProperty("displayName").stringValue = spec.Name;
            so.FindProperty("kind").enumValueIndex = (int)spec.Kind;
            so.FindProperty("mass").floatValue = spec.Mass;
            so.FindProperty("capacity").intValue = spec.Capacity;
            so.FindProperty("prefab").objectReferenceValue = prefab;
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(def);
            return def;
        }

        // ---- Helpers --------------------------------------------------------------------------
        private static GameObject Prim(PrimitiveType type, string name, Transform parent, Vector3 localPosition, Vector3 localScale, Material material)
        {
            var go = GameObject.CreatePrimitive(type);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPosition;
            go.transform.localScale = localScale;
            go.GetComponent<Renderer>().sharedMaterial = material;
            Object.DestroyImmediate(go.GetComponent<Collider>());
            MakeStatic(go);
            return go;
        }

        private static void MakeStatic(GameObject go) => SetStatic(go, true);

        private static void SetStatic(GameObject go, bool on) =>
            GameObjectUtility.SetStaticEditorFlags(go, on ? StaticEditorFlags.BatchingStatic : 0);

        private static void Set(Object target, System.Action<SerializedObject> edit)
        {
            var so = new SerializedObject(target);
            edit(so);
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void EnsureFolder(string parent, string name)
        {
            if (!AssetDatabase.IsValidFolder(parent + "/" + name)) AssetDatabase.CreateFolder(parent, name);
        }

        private static void AddSceneToBuild(string path)
        {
            var scenes = EditorBuildSettings.scenes;
            for (int i = 0; i < scenes.Length; i++)
                if (scenes[i].path == path) return;
            var list = new EditorBuildSettingsScene[scenes.Length + 1];
            list[0] = new EditorBuildSettingsScene(path, true);
            for (int i = 0; i < scenes.Length; i++) list[i + 1] = scenes[i];
            EditorBuildSettings.scenes = list;
        }
    }
}
