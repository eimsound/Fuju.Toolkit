using Fuju;
using Fuju.Animation;
using Fuju.Editor;
using Fuju.Fluent;
using Fuju.Markdown;
using static Fuju.Markdown.MarkdownUI;
using static Fuju.UI;

namespace Gallery;

/// <summary>
/// Fuju.Markdown: a sample document rendered beside its source, which can be edited, or streamed in again as an AI's
/// answer arrives, with the reveal effect and pacing of the user's choosing.
/// </summary>
public static partial class MarkdownPage
{
    public static Node Content() => new MarkdownDemo();

    private const string Sample = """
        # A sample document

        Renders **GitHub Flavored Markdown** in Fluent's style: *emphasis*, **strong**, ***both***, ~~strikethrough~~,
        `inline code`, [links](https://github.com/eimsound/Fuju) and autolinks such as https://nuget.org.
        Select across any of it and copy: the clipboard gets the text, its HTML and its Markdown.

        ## Lists

        - Fruit
          - Apples
          - Pears, with a longer line that wraps when the pane is narrow enough to need it
        - Vegetables
          1. Carrots
          2. Leeks

        1. Write the text.
        2. Stream it in.
        3. Watch it appear.

        ### Tasks

        - [x] Parse incrementally
        - [ ] Render LaTeX math
        - [ ] Click a box here: the source on the left changes

        > A block quote, with **strong** text.
        >
        > And a second paragraph in it.

        ## Code

        ```csharp
        public static Node Content() =>
            Markdown(() => Source, () => Streaming)
                .Reveal(TextEffects.Fade(Motion.Milliseconds(250), TimeSpan.FromMilliseconds(8)))
                .Pacing(MarkdownPacing.Smooth(200));
        ```

        ```sh
        dotnet add package Fuju.Markdown --prerelease
        dotnet run --project samples/Gallery -- --a-very-long-option-that-does-not-fit=on-one-line-so-the-block-scrolls-sideways
        ```

        ## Table

        | Left | Centre | Right |
        | :--- | :----: | ----: |
        | `a` | one | 1 |
        | `bb` | two | 22 |
        | `ccc` | three | 333 |

        ---

        That is the end of the sample.
        """;

    private sealed partial class MarkdownDemo : Component
    {
        private static readonly string[] EffectNames = ["None", "Fade", "Fade and rise"];
        private static readonly string[] UnitNames = ["Per cluster", "Per word"];
        private static readonly string[] PacingNames = ["Immediate", "Smooth, 60 a second", "Smooth, 200 a second"];

        [State] public partial string Source { get; set; } = Sample;
        [State] public partial bool Streaming { get; set; }
        [State] public partial string Status { get; set; } = "Links open in the browser; a task's check box changes the source.";
        [State] public partial int EffectChoice { get; set; } = 1;
        [State] public partial int UnitChoice { get; set; }
        [State] public partial int PacingChoice { get; set; } = 2;

        /// <summary>Streams the sample in again; executing it while it runs starts over.</summary>
        public Command Replay => field ??= new(StreamAsync, reentrancy: CommandReentrancy.CancelPrevious);

        protected override Node Build() => Column(
                Text("The sample's source on the left, rendered on the right. Edit the source and the view follows, parsing again only from the block the edit reaches. Stream plays the sample in again a few characters or words at a time, as an AI's answer arrives, with the effect and pacing chosen below.")
                    .Wrap(),
                Row(
                    AccentButton("Stream", Replay),
                    Button("Stop", Stop).Enabled(() => Replay.IsRunning),
                    Button("Reset", () =>
                    {
                        Stop();
                        Source = Sample;
                    }),
                    Text(() => Status).TextStyle(FluentTextStyles.Caption).Wrap().Grow())
                    .Gap(8)
                    .AlignItems(Align.Center),
                Wrap(
                    Column(Text("Reveal").TextStyle(FluentTextStyles.BodyStrong), RadioButtons(() => EffectChoice, i => EffectChoice = i, EffectNames)).Gap(8),
                    Column(Text("Stagger").TextStyle(FluentTextStyles.BodyStrong), RadioButtons(() => UnitChoice, i => UnitChoice = i, UnitNames)).Gap(8),
                    Column(Text("Pacing").TextStyle(FluentTextStyles.BodyStrong), RadioButtons(() => PacingChoice, i => PacingChoice = i, PacingNames)).Gap(8))
                    .Gap(items: 32, lines: 16),
                Row(
                    TextArea(() => Source, v => Source = v)
                        .ReadOnly(() => Streaming)
                        .AccessibleName("Markdown source")
                        .Height(600)
                        .Grow(),
                    ScrollView(Dynamic(View).Padding(4))
                        .Height(600)
                        .Grow())
                    .Gap(16))
            .Gap(16)
            .AlignItems(Align.Stretch);

        /// <summary>The view, made again when a choice changes, since its modifiers are set before it is shown.</summary>
        private Node View()
        {
            MarkdownView view = Markdown(() => Source, () => Streaming)
                .Pacing(PacingChoice switch
                {
                    1 => MarkdownPacing.Smooth(60),
                    2 => MarkdownPacing.Smooth(200),
                    _ => MarkdownPacing.Immediate,
                })
                .HighlightCode(SyntaxHighlighter.Default)
                .OnTaskToggle(ToggleTask);

            TextEffectUnit unit = UnitChoice == 1 ? TextEffectUnit.Word : TextEffectUnit.Cluster;
            TimeSpan stagger = TimeSpan.FromMilliseconds(unit == TextEffectUnit.Word ? 40 : 8);
            return EffectChoice switch
            {
                1 => view.Reveal(TextEffects.Fade(Motion.Milliseconds(300, Easing.FastOutSlowIn), stagger, unit)),
                2 => view.Reveal(TextEffects.FadeAndRise(Motion.Milliseconds(350, Easing.FastOutSlowIn), 8, stagger, unit)),
                _ => view,
            };
        }

        /// <summary>Checks or unchecks a task in the source: the character between its brackets.</summary>
        private void ToggleTask(ListItem item, bool isChecked)
        {
            int at = item.TaskMarkerStart + 1;
            string source = Source;
            if (item.TaskMarkerStart < 0 || at >= source.Length)
                return;
            Source = string.Concat(source.AsSpan(0, at), isChecked ? "x" : " ", source.AsSpan(at + 1));
            Status = isChecked ? "Task checked." : "Task unchecked.";
        }

        private void Stop()
        {
            if (!Replay.IsRunning)
                return;
            Replay.Cancel();
            Streaming = false;
            Status = "Stopped.";
        }

        /// <summary>
        /// Plays the sample in as an AI's answer arrives: pieces of a few characters to a few words, at irregular
        /// intervals, about 80 characters a second on average.
        /// </summary>
        private async Task StreamAsync(CancellationToken cancellationToken)
        {
            var random = new Random();
            Source = "";
            Streaming = true;
            Status = "Streaming.";
            int at = 0;
            while (at < Sample.Length)
            {
                int next = random.Next(4) == 0 ? at + random.Next(2, 7) : WordsAfter(at, random.Next(1, 4));
                next = Math.Min(next, Sample.Length);
                if (char.IsHighSurrogate(Sample[next - 1]))
                    next = Math.Min(next + 1, Sample.Length);
                await Task.Delay(random.Next(30, 250), cancellationToken);
                Source = Sample[..next];
                at = next;
            }

            Streaming = false;
            Status = "Streamed.";
        }

        /// <summary>The index after <paramref name="words"/> words from <paramref name="start"/>, with the space after each.</summary>
        private static int WordsAfter(int start, int words)
        {
            int at = start;
            for (int i = 0; i < words && at < Sample.Length; i++)
            {
                int space = Sample.IndexOfAny([' ', '\n'], at + 1);
                at = space < 0 ? Sample.Length : space + 1;
            }

            return at;
        }
    }
}
