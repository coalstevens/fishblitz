using System.Text;
using UnityEditor.Build;
using UnityEngine;

// BuildPlayerContext supplies the actual scene list, including profile overrides
// and BuildPipeline.BuildPlayer calls that do not use EditorBuildSettings.scenes.
public class SceneReferenceBuildGuard : BuildPlayerProcessor
{
    public override void PrepareForBuild(BuildPlayerContext context)
    {
        var issues = SceneReferenceEditorUtility.ValidateBuild(context.BuildPlayerOptions.scenes);
        var errors = new StringBuilder();
        foreach (var issue in issues)
        {
            string description = SceneReferenceEditorUtility.Describe(issue);
            if (issue.IsBuildBlocking)
                errors.AppendLine(description);
            else
                Debug.LogWarning("Scene Reference lookup warning: " + description);
        }
        if (errors.Length == 0)
            return;

        throw new BuildFailedException(
            "Build blocked: invalid scene-loading destinations in included content.\n" + errors);
    }
}
