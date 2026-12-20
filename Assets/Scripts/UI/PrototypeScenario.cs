using System;

/// <summary>選択されたプロダクトから独立したゲームを作る。定義と初期データはドメインに置く。</summary>
public static class PrototypeScenario
{
    public static GameSimulation Create() => ProductCatalog.Create("household");

    public static bool TryCreate(string id, uint seed, out GameSimulation game, out string error,
        DevelopmentProcess process = DevelopmentProcess.Free)
    {
        game = null;
        try
        {
            game = ProductCatalog.Create(id, seed, process);
            error = "";
            return true;
        }
        catch (Exception ex) when (ex is ArgumentException || ex is InvalidOperationException)
        {
            error = "プロダクトを開始できませんでした。" + ex.Message;
            return false;
        }
    }
}
