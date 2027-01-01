using System.Linq;
using Content.Shared._Asbestos.Medical;
using Content.Shared.FixedPoint;
using Robust.Client.UserInterface.Controls;

namespace Content.Client.HealthAnalyzer.UI;

public sealed partial class HealthAnalyzerWindow
{
    private static readonly FixedPoint2 ModeratePain = 10;
    private static readonly FixedPoint2 SeverePain = 30;

    private void AddPainConditions(AnalyzerPainReport? report, NetEntity? selectedPart)
    {
        if (report == null)
            return;

        foreach (var part in report.Parts)
        {
            if (selectedPart != null && part.Part != selectedPart)
                continue;

            var name = Loc.GetString("site-infection-part",
                ("symmetry", part.Symmetry.ToString()),
                ("type", part.Type.ToString().ToLowerInvariant()));

            if (part.OpenIncision)
                AddPainCondition(Loc.GetString("asbestos-analyzer-open-incision", ("part", name)),
                    Loc.GetString("asbestos-analyzer-open-incision-hint"));

            if (part.Causes.Count == 0)
                continue;

            var level = part.Pain >= SeverePain ? "severe" : part.Pain >= ModeratePain ? "moderate" : "mild";
            var causes = part.Causes.Select(x => Loc.GetString($"asbestos-analyzer-pain-cause-{x}"));
            AddPainCondition(Loc.GetString($"asbestos-analyzer-pain-{level}", ("part", name)), causes.ToArray());
        }

        if (report.PainkillersLeft is not { } left)
            return;

        var time = ("time", $"{(int) left.TotalMinutes}:{left.Seconds:D2}");
        if (report.StrongPainkillers)
            AddPainCondition(Loc.GetString("asbestos-analyzer-painkillers-strong", time));
        else
            AddPainCondition(Loc.GetString("asbestos-analyzer-painkillers", time), Loc.GetString("asbestos-analyzer-painkillers-hint"));
    }

    /// <summary>
    /// The window gets as wide as its longest line, so details go on short lines of their own.
    /// </summary>
    private void AddPainCondition(string title, params string[] details)
    {
        ConditionsListContainer.AddChild(new RichTextLabel
        {
            Text = title,
            Margin = new Thickness(0, 4, 0, 0),
        });

        foreach (var detail in details)
        {
            ConditionsListContainer.AddChild(new RichTextLabel
            {
                Text = detail,
                Margin = new Thickness(16, 0, 0, 0),
            });
        }
    }
}
