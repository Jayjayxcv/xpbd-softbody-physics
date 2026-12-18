using System;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.TestTools.TestRunner.Api;
using UnityEngine;

namespace CharacterCreator.Physics.Tests
{
    /// <summary>
    /// Starts this assembly's tests on the next editor update and returns at once; writes a
    /// pass/fail summary to outputs/&lt;step&gt;/test_summary.txt when the run ends.
    /// After a visual read, stop play mode and save the open scene before calling this.
    ///
    /// Exists because the Unity connector re-sends any call that runs longer than about
    /// 10 s, so a slow test run started directly through it gets run several times over.
    /// Usage from the connector:
    ///   CharacterCreator.Physics.Tests.TestLauncher.RunAsync("4b-2", "BoneQueryTests");
    /// The step only names the folder the summary goes to; each test writes its own
    /// results to its own step's folder. A null class runs every test in the assembly.
    /// </summary>
    public static class TestLauncher
    {
        public static string SummaryPath(string step) => Path.Combine(TestOutput.FolderFor(step), "test_summary.txt");

        public static void RunAsync(string step, string testClass = null)
        {
            string summaryPath = SummaryPath(step);
            Directory.CreateDirectory(TestOutput.FolderFor(step));
            File.WriteAllText(summaryPath, $"RUNNING {testClass ?? "all"} since {DateTime.Now:HH:mm:ss}\n");

            // Started from a one-shot update callback, not delayCall. With the Unity window in
            // the background, update keeps firing but delayCall can wait for minutes or never
            // fire (measured 2026-10-10: update within the second, delayCall not at all).
            EditorApplication.CallbackFunction start = null;
            start = () =>
            {
                EditorApplication.update -= start;

                var filter = new Filter
                {
                    testMode      = TestMode.EditMode,
                    assemblyNames = new[] { "CharacterCreator.Physics.Tests" },
                };
                if (!string.IsNullOrEmpty(testClass))
                    filter.groupNames = new[] { $"^CharacterCreator\\.Physics\\.Tests\\.{testClass}\\." };

                var api = ScriptableObject.CreateInstance<TestRunnerApi>();
                api.RegisterCallbacks(new SummaryWriter(api, testClass, summaryPath));
                api.Execute(new ExecutionSettings(filter));
            };
            EditorApplication.update += start;
        }

        sealed class SummaryWriter : ICallbacks
        {
            readonly TestRunnerApi _api;
            readonly string _label, _path;
            readonly DateTime _start = DateTime.Now;

            public SummaryWriter(TestRunnerApi api, string label, string path)
            {
                _api = api; _label = label ?? "all"; _path = path;
            }

            public void RunStarted(ITestAdaptor testsToRun) { }
            public void TestStarted(ITestAdaptor test) { }
            public void TestFinished(ITestResultAdaptor result) { }

            public void RunFinished(ITestResultAdaptor result)
            {
                var sb = new StringBuilder();
                sb.AppendLine($"FINISHED {_label}: {result.PassCount} passed, {result.FailCount} failed, " +
                              $"{result.SkipCount} skipped; {(DateTime.Now - _start).TotalSeconds:F1} s wall time");
                AppendLeaves(result, sb);
                File.WriteAllText(_path, sb.ToString());
                _api.UnregisterCallbacks(this);
            }

            static void AppendLeaves(ITestResultAdaptor r, StringBuilder sb)
            {
                if (!r.HasChildren)
                {
                    string message = string.IsNullOrEmpty(r.Message) ? "" : "  — " + r.Message.Trim().Replace("\n", " ");
                    sb.AppendLine($"  {r.TestStatus,-8} {r.Name}  ({r.Duration:F1} s){message}");
                    return;
                }
                foreach (ITestResultAdaptor child in r.Children) AppendLeaves(child, sb);
            }
        }
    }
}
