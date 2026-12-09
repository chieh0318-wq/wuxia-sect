using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Wuxia
{
    public sealed partial class Courtyard
    {
        private readonly Transform root;
        private readonly SectUI ui;
        private readonly SlotData[] slots;
        private readonly Renderer[] plots;
        private readonly Renderer[][] plotFrames;
        private readonly HashSet<int> plotLabels = new();
        private readonly Dictionary<Collider, int> slotTargets = new();
        private readonly Dictionary<Collider, DiscipleData> discipleTargets = new();
        private readonly Dictionary<string, Material> surfaces = new();
        private readonly List<Vector3> entrances = new();
        private readonly List<Transform> buildingLabels = new();
        private readonly List<Rect> buildingFootprints = new();
        private readonly List<(Rect area, float height)> paving = new();
        private readonly Dictionary<string, (Transform root, float height)> landmarks = new();
        private readonly Dictionary<int, (GameObject go, List<Collider> colliders)> placedBuildings = new();
        private readonly TangBuildingFactory halls;
        private readonly MaterialPropertyBlock paint = new();

        private readonly float yardWidth;

        public Courtyard(Transform parent, SectUI ui, SlotData[] slots, SlotData[] landscapeLots, int scale = 0)
        {
            root = new GameObject("Courtyard").transform;
            root.SetParent(parent, false);
            this.ui = ui;
            this.slots = slots;
            yardWidth = 42 + scale * 16;
            plots = new Renderer[slots.Length];
            plotFrames = new Renderer[slots.Length][];
            halls = new TangBuildingFactory(this);
            foreach (string name in new[] { "Solid", "Tile", "Paving", "Earth", "Plaster", "Timber", "Grass", "Fir", "Broadleaf" })
                surfaces.Add(name, Resources.Load<Material>("Materials/" + name));

            BuildMeadow();
            BuildPackedEarth(landscapeLots);
            BuildMountainRidges();
            foreach (float lane in new[] { -14f, -4f, 6f, 14f })
                Path(0, lane, yardWidth - 2, 1.4f);
            Path(5, 0, 2.8f, 48, true);
            Path(0, 9.5f, 12, 5.1f);

            float extension = (yardWidth - 42) / 2;
            Wall(0, 21, yardWidth, .55f);
            Wall(-yardWidth / 2, 0, .55f, 42);
            Wall(yardWidth / 2, 0, .55f, 42);
            Wall(-9.7f - extension / 2, -21, 22.6f + extension, .55f);
            Wall(17.1f + extension / 2, -21, 7.8f + extension, .55f);
            var gate = new GameObject("South mountain gate").transform;
            gate.SetParent(root, false);
            gate.localPosition = new Vector3(5, 0, -21);
            halls.Build(gate, "gate", 5.35f, 2.25f, 2.6f);

            for (int index = 0; index < slots.Length; index++)
            {
                if (slots[index] == null) continue;
                float x = slots[index].x, z = slots[index].z;
                var outline = new GameObject("Building plot").transform;
                outline.SetParent(root, false);
                for (int side = -1; side <= 1; side += 2)
                {
                    Part("Foundation edge", PrimitiveType.Cube, outline, new(x + side * 1.54f, -.021f, z),
                        new(.14f, .055f, 2.85f), Tint("#77736D"));
                    Part("Foundation edge", PrimitiveType.Cube, outline, new(x, -.021f, z + side * 1.42f),
                        new(3.13f, .055f, .14f), Tint("#77736D"));
                }
                // Tenka Sousei style: subtle warm sandstone foundation pad with delicate antique-gold frame.
                var tile = Part("Plot selection", PrimitiveType.Cube, outline, new(x, .04f, z),
                    new(2.96f, .04f, 2.68f), Tint("#A99470"), "Paving");
                var collider = tile.GetComponent<Collider>();
                collider.enabled = true;
                slotTargets.Add(collider, index);
                plots[index] = tile.GetComponent<Renderer>();
                plots[index].enabled = false;
                var frame = new List<Renderer>();
                for (int side = -1; side <= 1; side += 2)
                {
                    frame.Add(Part("Plot glow frame", PrimitiveType.Cube, outline, new(x + side * 1.49f, .075f, z),
                        new(.11f, .06f, 2.86f), Tint("#D9B66B")).GetComponent<Renderer>());
                    frame.Add(Part("Plot glow frame", PrimitiveType.Cube, outline, new(x, .075f, z + side * 1.37f),
                        new(3.08f, .06f, .11f), Tint("#D9B66B")).GetComponent<Renderer>());
                }
                foreach (var bar in frame) bar.enabled = false;
                plotFrames[index] = frame.ToArray();
            }

            var random = new System.Random(18);
            for (int i = 0; i < 76; i++)
            {
                float x = (float)random.NextDouble() * 97 - 48;
                float z = (float)random.NextDouble() * 89 - 36;
                if (Mathf.Abs(x) < yardWidth / 2 + 2 && Mathf.Abs(z) < 23 || Mathf.Abs(x - 5) < 4 && z < -21)
                    continue;
                Tree(x, z, Mathf.Lerp(.65f, 1.6f, (float)random.NextDouble()), i % 3 == 0);
                if (i % 4 == 0)
                    Part("Weathered rock", PrimitiveType.Sphere, root,
                        new(x + 2, MeadowHeight(x + 2, z - 1) + .12f, z - 1),
                        new(1.45f, .76f, 1.1f), Tint("#777A79"), "Paving");
            }
            PlantWallBases(random);
            Tree(-18.5f, 17.5f, 1.25f, true);
            Tree(18, 18, 1.15f, false);
            Tree(-18.4f, -18, 1.15f, false);

            foreach (float x in new[] { 2.7f, 7.3f })
            {
                Part("Lantern pedestal", PrimitiveType.Cube, root, new(x, .35f, -17), new(.38f, .7f, .38f), Tint("#8A8674"));
                Part("Stone lantern", PrimitiveType.Cube, root, new(x, .77f, -17), new(.55f, .23f, .55f), Tint("#BAB19E"));
                Part("Lantern cap", PrimitiveType.Cube, root, new(x, .94f, -17), new(.65f, .12f, .65f), Tint("#8A8674"));
                Part("Banner pole", PrimitiveType.Cylinder, root, new(x, 1.48f, -20), new(.08f, 1.48f, .08f), Tint("#44382D"));
                Part("Sect banner", PrimitiveType.Cube, root, new(x + .28f, 2.18f, -20), new(.6f, .97f, .045f), Tint("#82463C"));
            }
            Part("Water vat", PrimitiveType.Cylinder, root, new(8.5f, .35f, -16.6f), new(.91f, .35f, .91f), Tint("#554A42"), "Timber");
            Part("Water surface", PrimitiveType.Cylinder, root, new(8.5f, .705f, -16.6f), new(.72f, .012f, .72f), Tint("#56675E"));

            // #12 Visual Expansion: higher sect scales visibly add grand corner watch-towers & wing lanterns along expanded walls.
            if (scale >= 1)
            {
                float wx = yardWidth * 0.5f - 1.2f;
                foreach (float sx in new[] { -wx, wx })
                foreach (float sz in new[] { -19.5f, 19.5f })
                {
                    Part("Corner tower plinth", PrimitiveType.Cube, root, new(sx, .65f, sz), new(2.2f, 1.3f, 2.2f), Tint("#8D8779"), "Paving");
                    Part("Corner tower body", PrimitiveType.Cube, root, new(sx, 1.9f, sz), new(1.8f, 1.4f, 1.8f), Tint("#B89E7E"), "Plaster");
                    var roof = new GameObject("Corner tower roof").transform;
                    roof.SetParent(root, false);
                    roof.localPosition = new(sx, 0, sz);
                    halls.Roof(roof, 2.5f, 2.5f, 2.6f, .75f, true);
                }
            }
            if (scale >= 2)
            {
                // Grand honorific archway (山門牌樓) framing the main central avenue
                foreach (float px in new[] { 2.6f, 7.4f })
                    Part("Arch pillar", PrimitiveType.Cylinder, root, new(px, 1.8f, -12.5f), new(.22f, 1.8f, .22f), Tint("#7E2E24"), "Timber");
                Part("Arch lintel", PrimitiveType.Cube, root, new(5f, 3.35f, -12.5f), new(5.6f, .42f, .48f), Tint("#C9A45A"), "Timber");
            }
            StaticBatchingUtility.Combine(root.gameObject);
        }

        private readonly Dictionary<Collider, string> hallTargets = new();
        public bool TryGetHall(Collider target, out string id) => hallTargets.TryGetValue(target, out id);

        internal void PlaceFoundedHall(string id, string name, int index)
        {
            if (landmarks.ContainsKey(id)) return;
            var building = new GameObject(name).transform;
            building.SetParent(root, false);
            Vector3 pos = id switch
            {
                "training_hall" => new Vector3(-16.8f, 0f, 17.6f),
                "forge_hall" => new Vector3(-10.6f, 0f, 17.6f),
                "pharmacy_hall" => new Vector3(10.6f, 0f, 17.6f),
                "guest_hall" => new Vector3(16.8f, 0f, 17.6f),
                "scripture_tower" => new Vector3(yardWidth >= 56f ? -23.0f : -16.8f, 0f, yardWidth >= 56f ? 17.6f : 12.6f),
                _ => new Vector3((index % 2 == 0 ? -1f : 1f) * (10.6f + (index / 2) * 6.2f), 0f, 17.6f)
            };
            building.localPosition = pos;
            float top = halls.Build(building, id, 4.4f, 1.9f, 3f);
            foreach (var collider in building.GetComponentsInChildren<Collider>())
            {
                collider.enabled = true;
                hallTargets[collider] = id;
            }
            buildingFootprints.Add(new Rect(building.position.x - 2.6f, building.position.z - 2, 5.2f, 4));
            landmarks[id] = (building, top);
            buildingLabels.Add(building);
            ui.AddWorldLabel(building, Vector3.up * top, name);
            StaticBatchingUtility.Combine(building.gameObject);
        }

        public bool TryGetSlot(Collider target, out int index) => slotTargets.TryGetValue(target, out index);
        public bool TryGetDisciple(Collider target, out DiscipleData disciple) => discipleTargets.TryGetValue(target, out disciple);
        public bool TryGetLandmark(string id, out (Transform root, float height) landmark) => landmarks.TryGetValue(id, out landmark);
        /// <summary>
        /// Lights every empty plot (bright pad + glow frame + a floating 「可建空地（點擊建造）」 tag); built plots stay hidden.
        /// </summary>
        public void HighlightPlots(bool active)
        {
            PreviewCells(null);
            for (int index = 0; index < plots.Length; index++)
            {
                var plot = plots[index];
                if (plot == null) continue;
                bool empty = plot.transform.parent.gameObject.activeSelf;
                bool lit = active && empty;
                plot.enabled = lit;
                foreach (var bar in plotFrames[index] ?? System.Array.Empty<Renderer>())
                    bar.enabled = lit;
                bool labelled = plotLabels.Contains(index);
                if (lit && !labelled && index < plots.Length / 4)
                {
                    ui.AddWorldLabel(plot.transform, Vector3.up * 2.8f, "可建空地（點擊建造）");
                    plotLabels.Add(index);
                }
                else if (!lit && labelled)
                {
                    ui.RemoveWorldLabel(plot.transform);
                    plotLabels.Remove(index);
                }
            }
        }

        public bool PlotsHighlighted => plotLabels.Count > 0;

        private int[] previewCells;

        internal void PreviewCells(int[] cells)
        {
            if (previewCells != null && cells != null && previewCells.SequenceEqual(cells)) return;
            if (previewCells != null)
                foreach (int cell in previewCells) Paint(plots[cell], "Paving", Tint("#A99470"));
            previewCells = cells;
            if (cells != null)
                foreach (int cell in cells) Paint(plots[cell], "Solid", Tint("#E8C46A"));
        }

        public void PlaceBuilding(int index, BuildingData data, int[] cells, bool underConstruction = false, string labelOverride = null)
        {
            PreviewCells(null);
            if (placedBuildings.TryGetValue(index, out var prev))
            {
                foreach (var c in prev.colliders) slotTargets.Remove(c);
                if (prev.go != null)
                {
                    ui.RemoveWorldLabel(prev.go.transform);
                    buildingLabels.Remove(prev.go.transform);
                    prev.go.SetActive(false);
                    Object.Destroy(prev.go);
                }
                placedBuildings.Remove(index);
            }
            foreach (int cell in cells)
            {
                if (plotLabels.Remove(cell)) ui.RemoveWorldLabel(plots[cell].transform);
                plots[cell].transform.parent.gameObject.SetActive(false);
            }
            var building = new GameObject(data.name).transform;
            building.SetParent(root, false);
            bool full = cells.Length == 4;
            float centerX = full ? cells.Average(cell => slots[cell].x) :
                (slots[index].x + slots[cells.Length > 1 ? cells[1] : index].x) / 2;
            float centerZ = full ? cells.Average(cell => slots[cell].z) : slots[index].z;
            building.localPosition = new Vector3(centerX, 0, centerZ);
            float w = Mathf.Min(data.size[0], cells.Length == 1 ? 2.85f : 6.0f);
            float h = data.size[1], d = Mathf.Min(data.size[2], full ? 5.4f : 2.65f);
            buildingFootprints.Add(new Rect(building.position.x - w / 2, building.position.z - d / 2, w, d));
            float labelHeight;
            if (underConstruction)
            {
                labelHeight = BuildScaffolding(building, w, h, d);
            }
            else if (data.id == "yard")
            {
                var trainingGround = Part("Packed earth training ground", PrimitiveType.Cube, building, new(0, .035f, 0),
                    new(w, .14f, d), Color.white);
                PaintEarth(trainingGround.GetComponent<Renderer>(), new Vector4(.17f, .16f, .37f, .21f),
                    Tint("#ACA49A"));
                halls.Rack(building, -w * .30f, d * .29f);
                for (int i = 0; i < 3; i++)
                {
                    float x = -.25f + i * 1.05f;
                    Part("Wooden dummy", PrimitiveType.Cylinder, building, new(x, .78f, d * .24f),
                        new(.28f, .72f, .28f), Tint("#79583C"), "Timber");
                    Part("Training dummy arm", PrimitiveType.Cube, building, new(x, 1.08f, d * .24f),
                        new(.66f, .14f, .16f), Tint("#79583C"), "Timber");
                }
                labelHeight = 1.6f;
            }
            else if (data.id is "field" or "vegetable")
            {
                Part("Planting ground", PrimitiveType.Cube, building, new(0, .035f, 0),
                    new(w, .12f, d), Tint("#70503B"), "Earth");
                for (int row = -2; row <= 2; row++)
                    Part("Planted row", PrimitiveType.Cube, building, new(row * w / 6, .12f, 0),
                        new(.21f, .24f, d * .86f), Tint(data.id == "field" ? "#B0A063" : "#75894B"), "Grass");
                labelHeight = 1.35f;
            }
            else
                labelHeight = halls.Build(building, data.id, w, h, d);
            var cols = new List<Collider>();
            foreach (var collider in building.GetComponentsInChildren<Collider>())
            {
                collider.enabled = true;
                slotTargets.Add(collider, index);
                cols.Add(collider);
            }
            placedBuildings[index] = (building.gameObject, cols);
            landmarks[data.id] = (building, labelHeight);
            entrances.Add(building.position + Vector3.back * (d / 2 + 1.25f));
            workSites.Add((data.id, building.position, buildingFootprints[buildingFootprints.Count - 1])); // v1126e #4
            buildingLabels.Add(building);
            ui.AddWorldLabel(building, Vector3.up * labelHeight, labelOverride ?? (underConstruction ? $"{data.name}（施工中）" : data.name));
            StaticBatchingUtility.Combine(building.gameObject);
        }

        /// <summary>Tenka Sousei style Tang-era timber construction scaffolding for buildings with monthsLeft &gt; 0.</summary>
        private float BuildScaffolding(Transform parent, float w, float h, float d)
        {
            float scafH = Mathf.Clamp(h * 0.85f, 1.6f, 2.8f);
            // Dressed stone plinth & packed earth work floor
            Part("Stone foundation", PrimitiveType.Cube, parent, new(0, .14f, 0), new(w, .28f, d), Tint("#8D8779"), "Paving");
            Part("Work floor", PrimitiveType.Cube, parent, new(0, .29f, 0), new(w * .90f, .04f, d * .88f), Tint("#9A8466"), "Earth");
            // Perimeter timber scaffolding posts
            float hx = w * .44f, hz = d * .42f;
            foreach (float sx in new[] { -hx, 0f, hx })
            foreach (float sz in new[] { -hz, hz })
            {
                Part("Scaffold pole", PrimitiveType.Cylinder, parent, new(sx, .28f + scafH * .5f, sz),
                    new(.10f, scafH * .5f, .10f), Tint("#8B6943"), "Timber");
            }
            // Horizontal cross-beams & walkway planks
            foreach (float level in new[] { .28f + scafH * .48f, .28f + scafH * .90f })
            {
                Part("Beam front", PrimitiveType.Cube, parent, new(0, level, -hz), new(w * .94f, .10f, .12f), Tint("#A07B4F"), "Timber");
                Part("Beam back", PrimitiveType.Cube, parent, new(0, level, hz), new(w * .94f, .10f, .12f), Tint("#A07B4F"), "Timber");
                Part("Beam left", PrimitiveType.Cube, parent, new(-hx, level, 0), new(.12f, .10f, d * .90f), Tint("#A07B4F"), "Timber");
                Part("Beam right", PrimitiveType.Cube, parent, new(hx, level, 0), new(.12f, .10f, d * .90f), Tint("#A07B4F"), "Timber");
            }
            // Half-raised inner timber wall & ridge beam
            Part("Inner framing", PrimitiveType.Cube, parent, new(0, .28f + scafH * .28f, 0),
                new(w * .62f, scafH * .52f, d * .56f), Tint("#B9A587"), "Plaster");
            Part("Ridge beam", PrimitiveType.Cube, parent, new(0, .28f + scafH * .96f, 0),
                new(w * .78f, .14f, .16f), Tint("#6D4B2F"), "Timber");
            // Stacked timber logs & stone blocks beside foundation
            Part("Timber stack", PrimitiveType.Cube, parent, new(-w * .24f, .42f, -d * .22f),
                new(w * .28f, .24f, .34f), Tint("#7A5838"), "Timber");
            Part("Stone stack", PrimitiveType.Cube, parent, new(w * .24f, .44f, -d * .20f),
                new(.46f, .28f, .38f), Tint("#A6A092"), "Paving");
            return scafH + .85f;
        }

        public void RemoveBuilding(int index, int[] cells)
        {
            if (placedBuildings.TryGetValue(index, out var prev))
            {
                foreach (var c in prev.colliders) slotTargets.Remove(c);
                if (prev.go != null)
                {
                    ui.RemoveWorldLabel(prev.go.transform);
                    buildingLabels.Remove(prev.go.transform);
                    prev.go.SetActive(false);
                    Object.Destroy(prev.go);
                }
                placedBuildings.Remove(index);
            }
            foreach (int cell in cells ?? System.Array.Empty<int>())
            {
                if (cell >= 0 && cell < plots.Length && plots[cell] != null)
                    plots[cell].transform.parent.gameObject.SetActive(true);
            }
        }

        public void SpawnDisciple(DiscipleData data, Texture2D standee = null)
        {
            var person = new GameObject(data.name).transform;
            person.SetParent(root, false);
            // v1126e #4: each person starts at an open spot of their own across the yard (not a line on the south road).
            var rng = new System.Random(StableSeed(data.id ?? data.name));
            person.position = SpawnSpot(rng);
            var figure = CharacterFactory.BuildStandee(data, person, out var hit, standee: standee);
            discipleTargets.Add(hit, data);
            var walker = person.gameObject.AddComponent<DiscipleWalker>();
            walker.Rng = rng;
            walker.WorkBuildings = WorkBuildingsOf(data);
            walker.Initialize(entrances, buildingFootprints, Grounded, figure, NextSpot);
            ui.AddWorldLabel(person, CharacterFactory.StandeeLabelOffset, data.name, false);
        }

        internal void RemoveDisciple(DiscipleData disciple)
        {
            var hit = discipleTargets.FirstOrDefault(entry => entry.Value == disciple).Key;
            if (hit == null) return;
            discipleTargets.Remove(hit);
            var person = hit.transform.parent;
            ui.RemoveWorldLabel(person);
            person.gameObject.SetActive(false);
            UnityEngine.Object.Destroy(person.gameObject);
        }

        internal Vector3 Grounded(Vector3 position)
        {
            var point = new Vector2(position.x, position.z);
            position.y = -.055f;
            foreach (var (area, height) in paving)
                if (area.Contains(point)) position.y = Mathf.Max(position.y, height);
            return position;
        }

        private void Path(float x, float z, float w, float d, bool raised = false)
        {
            float height = raised ? .12f : .027f;
            paving.Add((new Rect(x - w / 2, z - d / 2, w, d), height + .0225f));
            Part("Stone curb", PrimitiveType.Cube, root, new(x, height - .064f, z),
                new(w + .25f, .13f, d + .25f), Tint("#99988E"));
            Part("Stone paving", PrimitiveType.Cube, root, new(x, height, z), new(w, .045f, d),
                Tint("#B9B8B1"), "Paving", new(w / 2.2f, d / 2.2f));
        }

        private void Wall(float x, float z, float w, float d)
        {
            var wall = new GameObject("Plastered perimeter wall").transform;
            wall.SetParent(root, false);
            wall.localPosition = new(x, 0, z);
            Part("Stone footing", PrimitiveType.Cube, wall, new(0, .18f, 0), new(w + .13f, .36f, d + .13f), Tint("#888475"), "Paving");
            Part("Whitewashed wall", PrimitiveType.Cube, wall, new(0, .96f, 0), new(w, 1.56f, d),
                Tint("#C4B49A"), "Plaster", new(Mathf.Max(w, d) / 2f, 1));
            var coping = new GameObject("Tile coping").transform;
            coping.SetParent(wall, false);
            if (d > w)
                coping.localRotation = Quaternion.Euler(0, 90, 0);
            halls.Roof(coping, Mathf.Max(w, d) + .24f, Mathf.Min(w, d) + .24f, 1.73f, .18f, true);
        }

        private void BuildMeadow()
        {
            const int cells = 72;
            int side = cells + 1;
            var points = new Vector3[side * side];
            var uv = new Vector2[points.Length];
            var faces = new int[cells * cells * 6];
            int index = 0;
            for (int z = 0; z < side; z++)
            for (int x = 0; x < side; x++)
            {
                float worldX = (x - cells * .5f) * 2.5f, worldZ = (z - cells * .5f) * 2.5f;
                int p = x + z * side;
                points[p] = new Vector3(worldX, MeadowHeight(worldX, worldZ), worldZ);
                uv[p] = new Vector2(worldX, worldZ) / 2.4f;
                if (x == cells || z == cells)
                    continue;
                faces[index++] = p;
                faces[index++] = p + side;
                faces[index++] = p + 1;
                faces[index++] = p + 1;
                faces[index++] = p + side;
                faces[index++] = p + side + 1;
            }
            var mesh = new Mesh { name = "Undulating grassland", vertices = points, uv = uv, triangles = faces };
            mesh.RecalculateNormals();
            mesh.RecalculateTangents();
            var meadow = new GameObject("Outer meadow", typeof(MeshFilter), typeof(MeshRenderer));
            meadow.transform.SetParent(root, false);
            meadow.GetComponent<MeshFilter>().sharedMesh = mesh;
            meadowSurface = meadow.GetComponent<MeshRenderer>();
            Paint(meadowSurface, "Grass", Tint("#8AA9AC"));
        }

        private static float MeadowHeight(float x, float z)
        {
            float margin = Mathf.Max(Mathf.Abs(x), Mathf.Abs(z));
            float outside = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(22, 46, margin));
            if (z < -21)
                outside *= Mathf.InverseLerp(2, 8, Mathf.Abs(x - 5));
            float valley = 23 * Mathf.SmoothStep(0, 1, Mathf.InverseLerp(23, 49, z))
                + Mathf.Max(0, z - 43) * 1.2f;
            return -.09f - valley + outside * (Mathf.PerlinNoise(x * .075f + 12, z * .075f + 17) - .45f) * 4.8f;
        }

        private void Tree(float x, float z, float size, bool broadleaf)
        {
            float baseHeight = MeadowHeight(x, z);
            Part("Tree trunk", PrimitiveType.Cylinder, root, new(x, baseHeight + 1.64f * size, z),
                new Vector3(.27f, 1.65f, .30f) * size, Tint("#554638"), "Timber");
            Vegetation.Build(this, root, new Vector3(x, baseHeight, z), size, broadleaf);
        }

        internal GameObject Part(string name, PrimitiveType type, Transform parent, Vector3 position,
            Vector3 size, Color color, string surface = "Solid", Vector2 tiling = default)
        {
            var piece = GameObject.CreatePrimitive(type);
            piece.name = name;
            piece.transform.SetParent(parent, false);
            piece.transform.localPosition = position;
            piece.transform.localScale = size;
            Paint(piece.GetComponent<Renderer>(), surface, color, tiling);
            piece.GetComponent<Collider>().enabled = false;
            return piece;
        }

        internal void Paint(Renderer renderer, string surface, Color color, Vector2 tiling = default)
        {
            renderer.sharedMaterial = surfaces[surface];
            paint.Clear();
            paint.SetColor("_BaseColor", color);
            if (tiling != default)
            {
                paint.SetVector("_BaseMap_ST", new Vector4(tiling.x, tiling.y, 0, 0));
                paint.SetVector("_BumpMap_ST", new Vector4(tiling.x, tiling.y, 0, 0));
            }
            renderer.SetPropertyBlock(paint);
        }

        internal static Color Tint(string hex) =>
            ColorUtility.TryParseHtmlString(hex, out var color) ? color : new Color(.55f, .52f, .44f);
    }
}
