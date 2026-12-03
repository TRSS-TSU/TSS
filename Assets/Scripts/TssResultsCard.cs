using System.Text;
using UnityEngine;
using UnityEngine.UI;

public sealed class TssResultsCard : MonoBehaviour
{
    [SerializeField] private Text title;
    [SerializeField] private Text status;
    [SerializeField] private Text detail;
    [SerializeField] private Text completedDetail;
    [SerializeField] private Text unmetDetail;

    public void Bind(TssAssessmentWorkPackage result, TssRubricResult rubric = null)
    {
        if (title) title.text = TssWorkPackageTitles.Get(result.WorkPackage);
        if (status)
        {
            status.text = result.IsComplete ? "PASS" : "INCOMPLETE";
            status.color = result.IsComplete ? new Color(.35f, 1f, .55f) : new Color(1f, .65f, .25f);
        }

        var completed = new StringBuilder("VERIFIED AT EXIT\n\n");
        var unmet = new StringBuilder();
        if (result.Conditions.Count > 0)
        {
            var passedCount = 0;
            var failed = new StringBuilder();
            foreach (var condition in result.Conditions)
            {
                var line = $"[{(condition.IsComplete ? "PASS" : "FAIL")}] {condition.Id} | {condition.Label}";
                if (condition.IsComplete)
                {
                    completed.AppendLine(line);
                    passedCount++;
                }
                else
                {
                    failed.AppendLine(line);
                }
            }
            if (passedCount == 0) completed.Append("None");
            unmet.Append(result.IsComplete ? "REMAINING CRITERIA\n\nNone" : "ACTIONABLE REMAINING CRITERIA\n\n");
            if (!result.IsComplete) unmet.Append(failed);
        }
        else
        {
            if (result.CompletedCriteria.Count == 0) completed.Append("None");
            else foreach (var item in result.CompletedCriteria) completed.AppendLine("[PASS] " + item);
            if (!result.IsComplete && result.UnmetCriteria.Count > 0)
                foreach (var item in result.UnmetCriteria) unmet.AppendLine("[ ] " + item);
        }

        if (rubric != null)
        {
            var tasks = System.Linq.Enumerable.Where(rubric.Tasks, t => t.WorkPackage == result.WorkPackage);
            var scored = new StringBuilder("RUBRIC TASKS - " + rubric.Version + "\n\n");
            var feedback = new StringBuilder("RUBRIC FEEDBACK\n\n");
            foreach (var task in tasks)
            {
                scored.AppendLine($"{task.Id} {(task.Critical ? "[CRITICAL] " : "")}{task.Title}");
                scored.AppendLine($"    {task.Earned:0.##}/{task.Maximum:0.##} points | {task.CorrectCount}/{task.Evidence.Count} correct");
                scored.AppendLine("    " + task.StateLabel + "\n");
                if (!task.IsCorrect)
                {
                    feedback.AppendLine(task.Id + (task.Critical ? " - CRITICAL FAILURE" : " - " + task.StateLabel));
                    foreach (var item in task.Evidence)
                        if (!item.Correct) feedback.AppendLine("    [ ] " + item.Label);
                    feedback.AppendLine();
                }
            }
            if (status)
            {
                var earned = System.Linq.Enumerable.Sum(tasks, t => t.Earned);
                var maximum = System.Linq.Enumerable.Sum(tasks, t => t.Maximum);
                status.text = rubric.IsValid ? $"{earned:0.##}/{maximum:0.##} POINTS" : "RUBRIC ERROR";
                status.color = !rubric.IsValid || System.Linq.Enumerable.Any(tasks, t => t.Critical && !t.IsCorrect) ? new Color(1f, .35f, .3f)
                    : earned == maximum ? new Color(.35f, 1f, .55f) : new Color(1f, .65f, .25f);
            }
            completed.Insert(0, scored + "TRAINING DIAGNOSTICS (NO ADDITIONAL POINTS)\n\n");
            unmet.Insert(0, feedback.ToString());
        }

        if (completedDetail && unmetDetail)
        {
            completedDetail.text = completed.ToString();
            unmetDetail.text = unmet.ToString();
            FitScrollContent(completedDetail);
            FitScrollContent(unmetDetail);
            if (detail) detail.gameObject.SetActive(false);
        }
        else if (detail)
        {
            detail.text = completed + "\n" + unmet;
        }
    }

    private static void FitScrollContent(Text text)
    {
        var viewport = text.GetComponentInParent<ScrollRect>()?.viewport;
        text.rectTransform.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical,
            Mathf.Max(viewport ? viewport.rect.height : 0f, text.preferredHeight));
    }
}
