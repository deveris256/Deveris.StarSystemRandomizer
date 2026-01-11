using Deveris.StarSystemRandomizer.Biom;
using Mutagen.Bethesda;
using Mutagen.Bethesda.Archives;
using Mutagen.Bethesda.Plugins;
using Mutagen.Bethesda.Plugins.Binary.Translations;
using Mutagen.Bethesda.Plugins.Order;
using Mutagen.Bethesda.Synthesis;
using Mutagen.Bethesda.Starfield;
using Noggog;

namespace Deveris.StarSystemRandomizer
{
    public class StarSystemRandomizerPatcherSettings
    {
        public List<string> NeverRandomizeTheseStars { get; set; } = new() { "_test2", "_test1" };
        public List<string> NeverRandomizeThesePlanets { get; set; } = new() { "VoliiAlpha" };
        public List<string> BiomesBa2Names { get; set; } = new() { "Starfield - PlanetData", "ShatteredSpace - Main01" };
        public int Seed { get; set; } = 128;
        public string BiomeOutputPath = "";
        public bool RandomizeBiomes = false;

        public int NumThreads = 2;
    }
    
    public class StarSystemRandomizerPatcher : IPatcher
    {
        public StarSystemRandomizerPatcherSettings Settings = new();

        float MaxX = 0.0f;
        float MaxY = 0.0f;
        float MaxZ = 0.0f;

        float MinX = 0.0f;
        float MinY = 0.0f;
        float MinZ = 0.0f;
        
        List<uint> _availableBiomeIds = new();
        List<FormKey> _availableBiomeFormKeys = new();
        Dictionary<string, List<uint>> _newBiomes = new();

        private List<string> LockedPlanetNames = new();

        private List<IArchiveFolder> ArchiveFolders = new();
        
        public StarSystemRandomizerPatcher(StarSystemRandomizerPatcherSettings settings)
        {
            Settings = settings;
        }

        public void LogInfo(string info)
        {
            Console.WriteLine($"[StarSystemRandomizer] {info}");
        }

        public static float ScaleToRange(double value, double oldMin, double oldMax, double newMin, double newMax)
        {
            double scale = (newMax - newMin) / (oldMax - oldMin);
            double newValue = newMin + (value - oldMin) * scale;
            return (float)newValue;
        }

        public static void SetMinMax(float x, ref float minX, ref float maxX)
        {
            if (x > maxX)
            {
                maxX = x;
            }
            else if (x < minX)
            {
                minX = x;
            }
        }

        public static float RandomizeNumber(Random seededRandom, float minValue, float maxValue)
        {
            float randomNumber = (float)seededRandom.NextDouble();
            return ScaleToRange(randomNumber, 0.0, 1.0, minValue, maxValue);
        }

        public void GetMinMax(IStarfieldModGetter starfield)
        {
            foreach (var star in starfield.Stars)
            {
                if (star.BNAM == null || star.EditorID == null)
                {
                    continue;
                }

                if (Settings.NeverRandomizeTheseStars.Contains(star.EditorID.ToLower()))
                {
                    LogInfo($"Skipped {star.EditorID} as of Never Randomize list.");
                    continue;
                }

                var x = star.BNAM.Value.X;
                var y = star.BNAM.Value.Y;
                var z = star.BNAM.Value.Z;

                SetMinMax(x, ref MinX, ref MaxX);
                SetMinMax(y, ref MinY, ref MaxY);
                SetMinMax(z, ref MinZ, ref MaxZ);
            }
        }

        public void LoadBiomeArchives(string dataFolder)
        {
            foreach (var arch in Settings.BiomesBa2Names)
            {
                var path = Path.Combine(dataFolder, arch+".ba2");
                if (!Path.Exists(path))
                {
                    LogInfo($"Archive {path} doesn't exist. Skipping...");
                    continue;
                }

                var archive = Archive.CreateReader(GameRelease.Starfield, path);

                if (archive.TryGetFolder("planetdata/biomemaps", out var archiveFolder))
                {
                    LogInfo($"Loaded {arch}.ba2");
                    ArchiveFolders.Add(archiveFolder);
                }
            }
        }
        
        private void LoadAvailableBiomes(IStarfieldModGetter? bMod)
        {
            if (bMod == null) { return;}
            foreach (var biome in bMod.Biomes)
            {
                if (biome.EditorID != null && biome.EditorID == "Gas_Giant_Template") { continue; }
                _availableBiomeIds.Add(biome.FormKey.ID);
                _availableBiomeFormKeys.Add(biome.FormKey);
            }
        }

        private void RandomizeSingleBiomFile(string biomeName, BiomFile biom)
        {
            List<uint> oldBiomeIDs = biom.biomStruct.BiomeIds.ToList();
            List<uint> newBiomeIds = biom.biomStruct.BiomeIds.ToList();
                    
            int randomIndex = 0; 
                    
            for (int i = 0; i < biom.biomStruct.NumBiomes; i++)
            {
                if (newBiomeIds[i] == 1554529) {continue;} // gas giant template biome
                
                var random = new Random(Settings.Seed + biom.GetHashCode() - i);
                randomIndex = random.Next(0, _availableBiomeIds.Count - 1); 
                
                newBiomeIds[i] = _availableBiomeIds[randomIndex];
            }

            for (int i = 0; i < biom.biomStruct.BiomeGridN.Length; i++)
            {
                biom.biomStruct.BiomeGridN[i] = newBiomeIds[oldBiomeIDs.IndexOf(biom.biomStruct.BiomeGridN[i])];
                biom.biomStruct.BiomeGridS[i] = newBiomeIds[oldBiomeIDs.IndexOf(biom.biomStruct.BiomeGridS[i])];
            }

            biom.biomStruct.BiomeIds = newBiomeIds.ToArray();
            _newBiomes.Add(biomeName, newBiomeIds);
        }

        public void LoadArchiveFiles(IArchiveFile archiveFile, string outputFolder)
        {
            if (!archiveFile.Path.ToLower().EndsWith(".biom")) { return; }
            var dirname = Path.GetDirectoryName(archiveFile.Path);
            if (dirname == null) { return; }
            var biomeName = Path.GetFileNameWithoutExtension(archiveFile.Path).Replace(" ", "").ToLower();

            if (_newBiomes.Keys.Contains(biomeName)) { return; } 
            
            if (Settings.NeverRandomizeThesePlanets.Contains(biomeName)) 
            {
                LogInfo($"Skipped {biomeName} as per skip list.");
                return;
            }

            var outBiomeFile = Path.Combine(outputFolder, archiveFile.Path);
            var outBiomeFolder = Path.Combine(outputFolder, dirname);
                
            if (!Path.Exists(outBiomeFolder))
            {
                LogInfo(outBiomeFolder);
                Directory.CreateDirectory(outBiomeFolder);
            }

            var stream = archiveFile.AsStream();
            var biom = new BiomFile(stream);

            RandomizeSingleBiomFile(biomeName, biom);

            using (var writer = new BinaryWriter(File.Open(outBiomeFile, FileMode.Create)))
            {
                biom.biomStruct.Write(writer);
            }
                
            LogInfo($"Randomized and wrote {outBiomeFile}");
        }
        
        public void RandomizeBiomes(string outputFolder, List<IStarfieldModGetter?> biomesMods, IStarfieldMod mod)
        {
            foreach (var biomeMod in biomesMods)
            {
                LoadAvailableBiomes(biomeMod);
            }

            List<Thread> threads = new();

            HashSet<string> tempDistinctNames = new();
            
            foreach (var archiveFolder in ArchiveFolders)
            {
                foreach (var archiveFile in archiveFolder.Files)
                {
                    string name = Path.GetFileNameWithoutExtension(archiveFile.Path).ToLower();
                    
                    if (tempDistinctNames.Contains(name)) { continue; }

                    tempDistinctNames.Add(name);
                    threads.Add(new Thread(() => LoadArchiveFiles(archiveFile, outputFolder)));
                }
            }

            int skip = 0;
            int batchCount = (threads.Count + Settings.NumThreads - 1) / Settings.NumThreads;
            
            for (int batch = 0; batch < batchCount; batch++)
            {
                foreach (var thread in threads.Skip(skip).Take(Settings.NumThreads))
                { thread.Start(); }

                foreach (var thread in threads.Skip(skip).Take(Settings.NumThreads))
                { thread.Join(); }

                skip += Settings.NumThreads;
            }
            
            foreach (var thread in threads)
            {
                thread.Join();
            }

            foreach (var bMod in biomesMods)
            {
                if (bMod == null) { continue; }
                
                foreach (var planet in bMod.Planets)
                {
                    if (planet.EditorID == null) {continue;}
                    var name = planet.EditorID.ToLower().Replace("planetdata", "");

                    if (!_newBiomes.Keys.Contains(name)) { continue; }
                    
                    var newBiomeIDs = _newBiomes[name];
                    var planetOverride = mod.Planets.GetOrAddAsOverride(planet);
                    
                    for (int i = 0; i < planetOverride.Biomes.Count; i++)
                    {
                        int idx = _availableBiomeIds.IndexOf(newBiomeIDs[i]);
                        planetOverride.Biomes[i].Biome.FormKey = _availableBiomeFormKeys[idx];
                    }
                }
            }
        }

        public void RandomizeStarPlacements(IStarfieldModGetter mainMod, IStarfieldMod mod)
        {
            foreach (var star in mainMod.Stars)
            {
                if (star.BNAM == null)
                {
                    continue;
                }

                if (star.EditorID == null || star.ID == null)
                {
                    continue;
                }
                
                if (Settings.NeverRandomizeTheseStars.Contains(star.EditorID.ToLower()))
                {
                    LogInfo($"Skipped {star.EditorID} as of Never Randomize list.");
                    continue;
                }

                Random seededRandom = new Random(Settings.Seed + (int)star.ID);

                var over = mod.Stars.GetOrAddAsOverride(star);
                P3Float value = new()
                {
                    X = RandomizeNumber(seededRandom, MinX, MaxX),
                    Y = RandomizeNumber(seededRandom, MinY, MaxY),
                    Z = RandomizeNumber(seededRandom, MinZ, MaxZ)
                };
                
                over.BNAM = value;
                LogInfo($"Randomized {star.EditorID}: X{value.X} Y{value.Y} Z{value.X}");
            }
        }
    }

    public class Program
    {
        private static Lazy<StarSystemRandomizerPatcherSettings> Settings = null!;
        
        public static async Task<int> Main(string[] args)
        {
            return await SynthesisPipeline.Instance
                .AddPatch<IStarfieldMod, IStarfieldModGetter>(RunPatch)
                .SetAutogeneratedSettings(
                    "StarSystemsRandomizerSettings",
                    "StarSystemsRandomizerSettings.json",
                    out Settings)
                .SetTypicalOpen(GameRelease.Starfield, "RandomizedStarSystems.esm")
                .Run(args);
        }

        public static void RunPatch(IPatcherState<IStarfieldMod, IStarfieldModGetter> state)
        {
            var randomizer = new StarSystemRandomizerPatcher(Settings.Value);
            var mod = state.PatchMod;
            var lo = state.LoadOrder.PriorityOrder
                .Where(x => x.Mod != null && x.Mod.Planets.Count > 0)
                .Select(x => x.Mod).ToList();
            
            bool LoadBiomes = Settings.Value.RandomizeBiomes;
            
            Settings.Value.NeverRandomizeTheseStars = Settings.Value.NeverRandomizeTheseStars.Select(x => $"{x.ToLower()}star").ToList();
            Settings.Value.NeverRandomizeThesePlanets = Settings.Value.NeverRandomizeThesePlanets.Select(x => x.ToLower()).ToList();

            Settings.Value.NumThreads = Settings.Value.NumThreads.Clamp(1, 512);
            
            foreach (var lomod in lo)
            {
                if (lomod == null) { continue; }
                if (lomod.Planets.Count == 0) { continue; }
                randomizer.GetMinMax(lomod);
            }

            if ((!Settings.Value.BiomeOutputPath.IsNullOrEmpty() ||
                 Path.Exists(Settings.Value.BiomeOutputPath)) && LoadBiomes)
            {
                randomizer.LoadBiomeArchives(state.DataFolderPath);
            }
            else { LoadBiomes = false; }
            
            foreach (var lomod in lo)
            {
                if (lomod == null) { continue; }
                randomizer.RandomizeStarPlacements(lomod, mod);
            }
            
            if (LoadBiomes)
            {
                randomizer.RandomizeBiomes(Settings.Value.BiomeOutputPath, lo, mod);
            }
        }
    }
}
