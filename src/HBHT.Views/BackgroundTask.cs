using Godot;

namespace HBHT.Views;

/// <summary>Tasks the editor and the program's pages start and don't wait for.</summary>
public static class BackgroundTask
{
    /// <summary>Prints what a fire-and-forget task threw, which would otherwise vanish, and hands it to <paramref name="failed"/> too.</summary>
    public static async Task Report(Task task, Action<Exception>? failed = null)
    {
        try
        {
            await task;
        }
        catch (Exception e)
        {
            GD.PrintErr(e.ToString());
            failed?.Invoke(e);
        }
    }
}
