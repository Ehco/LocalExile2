using GameServer.Data.Terrain.Generation;

namespace LevelGenTool;

static class Shared
{
    /// <summary>The generator's static hooks back to none (a long-lived process must not keep a command's).</summary>
    public static void ResetHooks()
    {
        LevelGenerator.FillStarting = null;
        LevelGenerator.PaintStarting = null;
        LevelGenerator.DungeonStage = null;
        LevelGenerator.DungeonRooms = null;
    }

    public static string Root()
    {
        string root = AppContext.BaseDirectory;
        while (!File.Exists(Path.Combine(root, "Tools", "ooz", "ooz_worker.mjs")))
            root = Path.GetDirectoryName(root.TrimEnd(Path.DirectorySeparatorChar))
                ?? throw new InvalidOperationException("Tools/ooz/ooz_worker.mjs not found above the build output");
        return root;
    }

}
