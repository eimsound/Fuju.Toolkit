using Fuju;
using Fuju.Editor;
using Fuju.Fluent;
using Fuju.Input;
using static Fuju.UI;

namespace Gallery;

/// <summary>A comparison of two revisions of a short guide.</summary>
public static class DiffEditorPage
{
    /// <summary>Builds the page.</summary>
    public static Node Content()
    {
        const string before = """
            # Walking map

            ## Introduction
            Pick a route from the list.
            Open the printed guide before leaving.

            ## Stops
            Station
            Library
            Market
            Bridge
            Observatory
            Park
            Ferry

            ## Directions
            Leave the station by the north exit.
            Turn right at the library.
            Follow the path along the river.
            Cross the footbridge.
            Stop for lunch at the observatory.

            ## Return
            Take the last ferry.
            """;
        string original = before.ReplaceLineEndings("\n");
        string after = original
            .Replace("Walking map", "Riverside walk")
            .Replace("Open the printed guide before leaving.\n", "")
            .Replace("Market", "Garden\nMuseum\nCourtyard")
            .Replace("Follow the path along the river.", "Follow the path along the river until you reach the old mill. Look for the trail sign beside the water wheel and turn left just before the steps.")
            .Replace("Take the last ferry.", "Check the timetable at the pier.\nTake the ferry back to the station.");
        var view = EditorUI.DiffEditor(original, after).AccessibleName("Walking guide changes").TestId("diff");
        var inline = new Signal<bool>(false);
        void Move(bool next)
        {
            if (next)
                view.NextChange();
            else
                view.PreviousChange();
            view.Focus(FocusOrigin.Program, preventScroll: true);
        }

        return Column(
            Text("Compare revisions").TextStyle(FluentTextStyles.Title),
            Text("− Original lines    + Modified lines").TextStyle(FluentTextStyles.BodyStrong),
            Text("Select text to copy from one revision. F6 switches sides. F7 and Shift+F7 move between changes.").Wrap(),
            UI.Wrap(
                ToggleSwitch("Inline", () => inline.Value, value => view.Inline = inline.Value = value),
                Button("Previous change", () => Move(false)),
                Button("Next change", () => Move(true))
            ).Gap(12, 8),
            view.Height(420)
        ).Gap(12);
    }
}
