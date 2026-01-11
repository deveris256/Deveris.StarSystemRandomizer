using System.Runtime.InteropServices;

namespace Deveris.StarSystemRandomizer.Biom;

public class BiomFile
{
    public static int[] known_resource_ids = [8, 88, 0, 80, 1, 81, 2, 82, 3, 83, 4, 84];
    public static readonly uint[] gridSize = { 0x100, 0x100 };
    public static readonly uint gridFlatSize = gridSize[0] * gridSize[1];

    public BiomStruct biomStruct;

    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    public struct BiomStruct
    {
        public const ushort Magic = 0x105;

        public UInt32 NumBiomes;
        public UInt32[] BiomeIds;

        public const uint Constant2 = 2;
        public static readonly uint[] GridSize = { 0x100, 0x100 };
        public uint GridFlatSize = gridFlatSize;

        public UInt32[] BiomeGridN;
        public byte[] ResrcGridN;
        public UInt32[] BiomeGridS;
        public byte[] ResrcGridS;

        public BiomStruct(BinaryReader reader)
        {
            NumBiomes = reader.ReadUInt32();

            // Biome IDs
            BiomeIds = new uint[NumBiomes];
            for (int i = 0; i < NumBiomes; i++)
            {
                BiomeIds[i] = reader.ReadUInt32();
            }

            reader.ReadUInt32(); // Unk, Value is 2(?)

            reader.ReadUInt32(); // Grid Size [2]
            reader.ReadUInt32(); // Grid Size [2]
            reader.ReadUInt32(); // Grid Flatsize

            // Biome Grid 1
            BiomeGridN = new uint[GridFlatSize];
            for (int i = 0; i < GridFlatSize; i++)
            {
                BiomeGridN[i] = reader.ReadUInt32();
            }
            reader.ReadUInt32(); // Grid Flatsize

            // Res Grid 1
            ResrcGridN = reader.ReadBytes((int)GridFlatSize);

            reader.ReadUInt32(); // Grid Size [2]
            reader.ReadUInt32(); // Grid Size [2]
            reader.ReadUInt32(); // Grid Flatsize

            // Biome Grid 2
            BiomeGridS = new uint[GridFlatSize];
            for (int i = 0; i < GridFlatSize; i++)
            {
                BiomeGridS[i] = reader.ReadUInt32();
            }
            reader.ReadUInt32(); // Grid Flatsize

            // Res Grid 2
            ResrcGridS = reader.ReadBytes((int)GridFlatSize);
        }

        public void Write(BinaryWriter writer)
        {
            writer.Write(Magic);
            writer.Write((uint)BiomeIds.Length);
            foreach (var id in BiomeIds) { writer.Write(id); }
            writer.Write((uint)2);

            writer.Write(GridSize[0]);
            writer.Write(GridSize[1]);
            writer.Write(GridFlatSize);

            for (int i = 0; i < GridFlatSize; i++) { writer.Write(BiomeGridN[i]); }

            writer.Write(GridFlatSize);
            for (int i = 0; i < GridFlatSize; i++) { writer.Write(ResrcGridN[i]); }


            writer.Write(GridSize[0]);
            writer.Write(GridSize[1]);
            writer.Write(GridFlatSize);

            for (int i = 0; i < GridFlatSize; i++) { writer.Write(BiomeGridS[i]); }

            writer.Write(GridFlatSize);
            for (int i = 0; i < GridFlatSize; i++) { writer.Write(ResrcGridS[i]); }

            writer.Close();
        }
    }

    public enum BiomDataSide
    {
        N,
        S,
        NULL
    }

    public BiomFile(string filePath)
    {
        using (var stream = new FileStream(filePath, FileMode.Open))
        using (var reader = new BinaryReader(stream))
        {
            if (reader.ReadUInt16() != BiomStruct.Magic)
            { throw new InvalidDataException("Invalid biom file (invalid magic number)"); }

            BiomStruct biom = new(reader);

            biomStruct = biom;
        }
    }

    public BiomFile(Stream stream)
    {
        using (var reader = new BinaryReader(stream))
        {
            if (reader.ReadUInt16() != BiomStruct.Magic)
            { throw new InvalidDataException("Invalid biom file (invalid magic number)"); }

            BiomStruct biom = new(reader);

            biomStruct = biom;
        }
    }
}