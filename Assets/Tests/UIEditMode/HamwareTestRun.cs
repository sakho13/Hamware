#if UNITY_EDITOR
using System.IO;
using UnityEditor;
using UnityEditor.TestTools.TestRunner.Api;
using UnityEngine;

/// <summary>メニューから起動したテストだけ、ドメイン再読込をまたいでXMLを保存する。</summary>
internal sealed class HamwareTestRun : ICallbacks
{
    private const string ResultPath = "Hamware.Tests.ResultPath";

    [InitializeOnLoadMethod]
    private static void Register()
    {
        TestRunnerApi.RegisterTestCallback(new HamwareTestRun());
    }

    [MenuItem("Hamware/Tests/EditMode + XML")]
    private static void RunEditMode() => Run(TestMode.EditMode);

    [MenuItem("Hamware/Tests/PlayMode + XML")]
    private static void RunPlayMode() => Run(TestMode.PlayMode);

    private static void Run(TestMode mode)
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling) return;
        var path = Path.GetFullPath(Path.Combine("Library", "Hamware-" + mode + ".xml"));
        var api = ScriptableObject.CreateInstance<TestRunnerApi>();
        try
        {
            SessionState.SetString(ResultPath, path);
            api.Execute(new ExecutionSettings(new Filter { testMode = mode }));
        }
        catch
        {
            SessionState.EraseString(ResultPath);
            throw;
        }
        finally { Object.DestroyImmediate(api); }
    }

    public void RunFinished(ITestResultAdaptor result)
    {
        var path = SessionState.GetString(ResultPath, "");
        if (string.IsNullOrEmpty(path)) return;
        SessionState.EraseString(ResultPath);
        TestRunnerApi.SaveResultToFile(result, path);
        Debug.Log("Hamware テスト結果 " + path);
    }

    public void RunStarted(ITestAdaptor tests) { }
    public void TestStarted(ITestAdaptor test) { }
    public void TestFinished(ITestResultAdaptor result) { }
}
#endif
