// The queue of codes and the two ways to enter them: by itself in a game's SHiFT menu, or one press at a time on the website.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace ShiftKey
{
    public enum Teach { Done, Box, Submit, Answer, Colour, Close }

    // How one step of a game's menu is done: "click" in the middle of a box, "look" at a box, "enter", or "none".
    public class Step
    {
        public string Kind = "none";

        // The middle and size of the box, as shares of the game window. Version 3 saved no size.
        public float X, Y, Width, Height;

        public static Step Around(Rectangle box, Size window)
        {
            return new Step
            {
                X = (box.X + box.Width / 2f) / window.Width, Y = (box.Y + box.Height / 2f) / window.Height,
                Width = box.Width / (float)window.Width, Height = box.Height / (float)window.Height
            };
        }

        public Rectangle In(Size window)
        {
            var width = Width > 0 ? Math.Max(1, (int)Math.Round(Width * window.Width)) : 30;
            var height = Height > 0 ? Math.Max(1, (int)Math.Round(Height * window.Height)) : 30;
            return new Rectangle((int)Math.Round(X * window.Width - width / 2f), (int)Math.Round(Y * window.Height - height / 2f), width, height);
        }
    }

    // A box that the person dragged, and the picture of the game that it was dragged on.
    public class Picked
    {
        public Step Box;
        public Bitmap Picture;
    }

    // Asks for a box. The step holds the box to start from, or is null. Returns null when the person cancels.
    public delegate Task<Picked> PickBox(Target game, string text, Step start, CancellationToken stop);

    public class MenuSteps
    {
        public Step Box, Submit, Answer, Close;
        public Meaning Colours = new Meaning();
        public bool Complete { get { return Box != null && Submit != null && Answer != null && Close != null; } }
    }

    public class Progress
    {
        public string Headline = "", Detail = "", Help = "", Note = "";
        public int Done, Total, Passed, Failed, Unknown;
        public bool Problem, Busy;
        public Teach Teaching = Teach.Done;
        public List<string> Recent = new List<string>();

        public Progress Copy()
        {
            var copy = (Progress)MemberwiseClone();
            copy.Recent = new List<string>(Recent);
            return copy;
        }
    }

    // One code for one game on one platform. In a game, Game is where the code is entered, even if the code is for another game.
    public class Job
    {
        public CodeEntry Code;
        public string Game, Platform;
        public string Where { get { return Catalog.NameOf(Catalog.Games, Game) + " on " + Catalog.NameOf(Catalog.Platforms, Platform); } }
        public override string ToString()
        {
            return Code.Code + (Code.IsFor(Game) ? "" : "  for " + string.Join(", ", Code.Games.Select(g => Catalog.NameOf(Catalog.Games, g))))
                + (Code.Reward == "" ? "" : "  " + Code.Reward);
        }
    }

    public class Typist
    {
        readonly Settings settings;
        readonly Action<Progress> report;
        readonly Action<Rectangle> clearOverlay;
        readonly PickBox pick;
        readonly History history = new History();
        Progress now = new Progress();
        CodeList lists; // as last read
        List<Job> queue;
        bool preview; // the queue is only there to show its length
        Job last;
        string store;
        int listed; // codes for the current choice, used ones included
        string lastResult = Result.NotRead;
        int misses; // codes in a row without a pass
        double? strange; // a colour that the person is asked to explain
        Teach teaching = Teach.Done;
        MenuSteps lesson; // what was learned so far, null when no menu is being taught
        bool teachAgain;
        string lessonResult = Result.NotRead;
        Bitmap beforeAnswer; // the window just before the first code was redeemed

        // clearOverlay moves the overlay out of the way when it covers a part of the game that is about to be clicked or read.
        public Typist(Settings settings, Action<Progress> report, Action<Rectangle> clearOverlay, PickBox pick)
        {
            this.settings = settings;
            this.report = report;
            this.clearOverlay = clearOverlay;
            this.pick = pick;
        }

        string Hotkey { get { return Settings.Describe(settings.Hotkey); } }

        string Choice { get { return settings.Choice + (settings.InGame ? "" : " on the website"); } }

        // The game whose code box is used.
        string Box { get { return settings.OtherGames ? settings.Box : settings.Game; } }

        // True after the person turned the overlay's arrows, until the game in front is compared with that choice.
        public bool ChosenByHand;

        public void ShowMenu()
        {
            if (teaching != Teach.Done) { Ask(); return; }
            if (lists != null && queue != null && listed == 0) { NoCodes(); return; }
            Say("Ready", settings.InGame
                ? "Open the code box: " + Catalog.MenuOf(Box) + "." : "Click the code box on the SHiFT website.",
                "Press " + Hotkey + " to start");
        }

        void NoCodes()
        {
            Say("No codes for this", "The lists have no current codes for " + Choice + ". "
                + string.Join(". ", lists.Problems.DefaultIfEmpty("Try Update codes later")) + ".", "");
        }

        // After a change of game, mode or settings.
        public void Changed()
        {
            queue = null;
            teachAgain = false;
            StopTeaching();
            now = new Progress();
            if (lists != null) LineUp();
            ShowMenu();
        }

        // Shows how many codes are left, from the saved lists.
        public async Task Preview(CancellationToken stop)
        {
            try
            {
                if (CodeSource.Updated != null && queue == null) { lists = await CodeSource.Load(false, stop); LineUp(); }
            }
            catch (Exception e) { App.Log("Reading the saved lists: " + e.Message); }
            ShowMenu();
        }

        // The next press teaches this game's menu again, starting from the boxes it has.
        public void TeachAgain()
        {
            StopTeaching();
            teachAgain = true;
            ShowMenu();
        }

        void StopTeaching()
        {
            teaching = Teach.Done;
            lesson = null;
            if (beforeAnswer != null) beforeAnswer.Dispose();
            beforeAnswer = null;
        }

        // Puts this game's failed codes back in line. Red does not tell a dead code from "try again later".
        public void RetryFailed()
        {
            Func<UsedCode, bool> failed = u => u.Result == Result.Failed && u.Game == Box && (store == null || u.Platform == store);
            var count = history.All.Count(failed);
            history.Remove(failed);
            Changed();
            Say(count == 0 ? "No failed codes" : "Failed codes put back", count + " codes for " + Choice + " will be entered again.",
                "Press " + Hotkey + " to start");
        }

        public List<UsedCode> Used { get { return history.All; } }

        // Puts codes back in line, for example when the game did not accept them.
        public void EnterAgain(ICollection<UsedCode> codes)
        {
            history.Remove(codes.Contains);
            Changed();
        }

        public void Skip()
        {
            if (queue == null || queue.Count == 0) return;
            Finished(queue[0], Result.Skipped);
            ShowMenu();
        }

        public void Repeat()
        {
            if (last == null || queue == null || queue.Contains(last)) return;
            var again = last;
            queue.Insert(0, again);
            history.Remove(u => u.Code == again.Code.Code && u.Game == again.Game && u.Platform == again.Platform);
            now.Done--;
            Count(lastResult, -1);
            if (now.Recent.Count > 0) now.Recent.RemoveAt(0);
            ShowMenu();
        }

        public async Task Update(CancellationToken stop)
        {
            try
            {
                StopTeaching();
                await Fill(true, stop);
                now.Problem = lists.Problems.Count > 0;
                Say(now.Problem ? "Not every list was updated" : "Lists updated",
                    queue.Count + " codes left for " + Choice + ". " + string.Join(". ", lists.Problems),
                    "Press " + Hotkey + " to start");
            }
            catch (StopRun e) { now.Problem = true; Say("Not updated", e.Message, ""); }
            catch (OperationCanceledException) { ShowMenu(); }
            catch (Exception e)
            {
                App.Log(e.ToString());
                now.Problem = true;
                Say("Not updated", e.Message, "");
            }
        }

        // One press of the hotkey or the overlay's start button. choice is "enter" or "none" when a lesson button was used instead.
        public async Task Press(string choice, CancellationToken stop)
        {
            try
            {
                var target = Target.Current();
                if (target == null) throw new StopRun("Click into the game or the code box first.");
                if (settings.InGame) DetectGame(target);
                if (teaching == Teach.Colour && lesson == null)
                {
                    await Explained(target, choice, stop);
                    return;
                }
                if (queue == null || queue.Count == 0 || preview) await Fill(false, stop);
                if (queue.Count == 0)
                {
                    if (listed == 0) NoCodes();
                    else Say("No codes left", "Every code on the list was already entered. Try Update codes, or put some back with Used codes.", "");
                    return;
                }
                if (!settings.InGame) await TypeOnPage(target, stop);
                else if (teaching != Teach.Done) await Learn(target, choice, stop);
                else if (Steps != null && !teachAgain) await EnterAll(target, stop);
                else
                {
                    lesson = new MenuSteps();
                    teaching = Teach.Box;
                    Ask();
                }
            }
            catch (StopRun e) { now.Problem = true; Say("Stopped", e.Message, "Press " + Hotkey + " to carry on"); }
            catch (OperationCanceledException) { Say("Paused", "The code that was under way is entered again next time.", "Press " + Hotkey + " to carry on"); }
            catch (Exception e)
            {
                App.Log(e.ToString());
                now.Problem = true;
                Say("Something went wrong", e.Message, "");
            }
        }

        MenuSteps Steps
        {
            get
            {
                MenuSteps steps;
                return settings.Menus.TryGetValue(Box, out steps) && steps != null && steps.Complete ? steps : null;
            }
        }

        static string Short(string game) { return Catalog.NameOf(Catalog.Games, game).Replace("Borderlands: ", ""); }

        void DetectGame(Target target)
        {
            if (target.IsBrowser) throw new StopRun("A browser is in front. Switch to the game, or choose Website below.");
            var name = target.ProcessName.ToLowerInvariant();
            var game = name.Contains("borderlands4") ? "oak2" : name.Contains("borderlands3") ? "oak" : name.Contains("borderlands2") ? "willow2"
                : name.Contains("presequel") ? "cork" : name.Contains("borderlandsgoty") ? "mopane" : name.Contains("wonderlands") ? "daffodil" : name.Contains("godfall") ? "swan" : null;
            var from = target.Store ?? (settings.Platforms.Contains("epic") && !settings.Platforms.Contains("steam") ? "epic" : "steam");
            if (settings.OtherGames)
            {
                if (game == null) game = settings.Box;
                if (game == settings.Box && from == store) return;
                store = from;
                queue = null;
                StopTeaching();
                teachAgain &= game == settings.Box;
                settings.Box = game;
                settings.Save();
                return;
            }
            var byHand = ChosenByHand;
            ChosenByHand = false;
            if (byHand && game != null && game != settings.Game)
                throw new StopRun(Short(game) + " is in front, not " + Short(settings.Game) + ". Open that game to enter its codes, or press again for " + Short(game) + ".");
            if ((game == null || game == settings.Game) && from == store) return;
            store = from;
            queue = null;
            StopTeaching();
            if (game == null || game == settings.Game) return;
            settings.Game = game;
            teachAgain = false;
            settings.Save();
        }

        // ---- Website: one code per press, because the page needs a click on the platform in between.

        async Task TypeOnPage(Target target, CancellationToken stop)
        {
            var job = queue[0];
            Busy("Typing " + (now.Done + 1) + " of " + now.Total, job.ToString());
            await target.TypeInPage(job.Code.Code, stop);
            if (settings.PressEnter)
            {
                await target.Wait(settings.EnterDelay, stop);
                await target.PressEnter(stop);
            }
            Finished(job, Result.NotRead);
            Say("Typed " + now.Done + " of " + now.Total, "Redeem it for " + job.Where + (queue.Count == 0 ? ". That was the last one."
                : ", then click the code box again."), queue.Count == 0 ? "" : "Press " + Hotkey + " for the next code");
        }

        // ---- Game: the first code teaches the menu, the rest follow by themselves.

        void Ask()
        {
            var help = "Press " + Hotkey + " to drag a box";
            if (teaching == Teach.Box)
                Say((Old == null || Old.Complete ? "Teach me this menu" : "This version needs a new setup") + ": 1 of 4",
                    "Open the code box: " + Catalog.MenuOf(Box) + ".", help);
            else if (teaching == Teach.Submit)
                Say("Teach me this menu: 2 of 4", "Next is the button that redeems the code. Or choose Enter below if that key does it.", help);
            else if (teaching == Teach.Answer)
                Say("Teach me this menu: 3 of 4", "Wait until the game's red or blue answer shows, then press the hotkey right away.", help);
            else if (teaching == Teach.Colour)
                Say("Did this code pass or fail?", "The answer was neither red nor blue. ShiftKey will remember its colour. "
                    + (lesson == null ? last : queue[0]).Code.Code, "Choose below, or press " + Hotkey + " if you can't tell");
            else
                Say("Teach me this menu: 4 of 4", "Last is the button that closes the answer. Or choose below if it goes away by itself.", help);
        }

        // What is saved for this game, complete or not.
        MenuSteps Old
        {
            get
            {
                MenuSteps steps;
                return settings.Menus.TryGetValue(Box, out steps) ? steps : null;
            }
        }

        // Where the box for the current step was the last time, or null.
        Step OldStep
        {
            get
            {
                if (Old == null) return null;
                var step = teaching == Teach.Box ? Old.Box : teaching == Teach.Submit ? Old.Submit : teaching == Teach.Answer ? Old.Answer : Old.Close;
                return step != null && (step.Kind == "click" || step.Kind == "look") ? step : null;
            }
        }

        string BoxText
        {
            get
            {
                return teaching == Teach.Box ? "Drag a box over the place where the code is typed."
                    : teaching == Teach.Submit ? "Drag a box over the button that redeems the code."
                    : teaching == Teach.Answer ? "Drag a box tightly around the red or blue part of the answer."
                    : "Drag a box over the button that closes the answer.";
            }
        }

        async Task Learn(Target target, string choice, CancellationToken stop)
        {
            if (teaching == Teach.Colour)
            {
                Remember(lesson, choice);
                lessonResult = choice ?? Result.Unknown;
                teaching = Teach.Close;
                Ask();
                return;
            }
            var step = new Step { Kind = choice };
            if (choice == null)
            {
                var picked = await pick(target, BoxText, OldStep, stop);
                if (picked == null) { Ask(); return; }
                using (picked.Picture)
                {
                    step = picked.Box;
                    step.Kind = teaching == Teach.Answer ? "look" : "click";
                    if (teaching == Teach.Answer) LearnAnswer(step, picked.Picture);
                }
                await target.Wait(0.2m, stop); // until the game shows again
            }
            var job = queue[0];
            if (teaching == Teach.Box)
            {
                lesson.Box = step;
                Busy("Typing the first code", job.ToString());
                await Do(target, step, stop);
                await target.Wait(0.4m, stop);
                await target.TypeInGame(job.Code.Code, stop);
                teaching = Teach.Submit;
                Ask();
            }
            else if (teaching == Teach.Submit)
            {
                lesson.Submit = step;
                Busy("Redeeming the first code", job.ToString());
                await target.Wait(0.2m, stop);
                if (beforeAnswer != null) beforeAnswer.Dispose();
                beforeAnswer = Target.Look(target.Area());
                await Do(target, step, stop);
                teaching = Teach.Answer;
                Ask();
            }
            else if (teaching == Teach.Answer)
            {
                if (step.Kind == "none") { strange = null; lessonResult = Result.NotRead; }
                lesson.Answer = step;
                teaching = strange.HasValue ? Teach.Colour : Teach.Close;
                Ask();
            }
            else
            {
                lesson.Close = step;
                await Do(target, step, stop);
                settings.Menus[Box] = lesson;
                teachAgain = false;
                settings.Save();
                var looks = lesson.Answer.Kind == "look";
                StopTeaching();
                Finished(job, lessonResult);
                var read = !looks ? "" : lessonResult == Result.Unknown ? "No red or blue was in that box. Watch if the next answer is read. "
                    : "The first code " + lessonResult + ". ";
                Say("Menu learned", read + (queue.Count == 0 ? "That was the only code." : "Check that the code box is showing again."),
                    queue.Count == 0 ? "" : "Press " + Hotkey + " to enter the other " + queue.Count);
            }
        }

        // Reads the first answer from the picture that the box was dragged on.
        void LearnAnswer(Step step, Bitmap picture)
        {
            var before = Colours.Of(beforeAnswer, step.In(beforeAnswer.Size));
            var after = Colours.Of(picture, step.In(picture.Size));
            var read = lesson.Colours.Read(before, after);
            strange = read == null ? after.NewHue(before) : null;
            if (read == null && !strange.HasValue && (lesson.Colours.Shows(before, Result.Passed) || lesson.Colours.Shows(before, Result.Failed)))
                throw new StopRun("That place was already red or blue before the answer came. Box a part that changes.");
            lessonResult = read ?? Result.Unknown;
        }

        void Remember(MenuSteps steps, string choice)
        {
            if (choice == Result.Passed) steps.Colours.PassHue = strange;
            if (choice == Result.Failed) steps.Colours.FailHue = strange;
        }

        // The person said what an unfamiliar colour means, or could not tell. The answer is still open in the game.
        async Task Explained(Target target, string choice, CancellationToken stop)
        {
            var steps = Steps;
            teaching = Teach.Done;
            if (choice != null)
            {
                Remember(steps, choice);
                settings.Save();
                SetResult(choice);
            }
            await CloseAnswer(target, steps, stop);
            await EnterAll(target, stop);
        }

        async Task CloseAnswer(Target target, MenuSteps steps, CancellationToken stop)
        {
            await Do(target, steps.Close, stop);
            await target.Wait(1, stop);
        }

        async Task EnterAll(Target target, CancellationToken stop)
        {
            var steps = Steps;
            var looks = steps.Answer.Kind == "look";
            misses = 0;
            while (queue.Count > 0)
            {
                var job = queue[0];
                Busy("Entering " + (now.Done + 1) + " of " + now.Total, job.ToString());
                await Do(target, steps.Box, stop);
                await target.Wait(0.4m, stop);
                await target.TypeInGame(job.Code.Code, stop);
                Colours before = null;
                if (looks) before = await LookBefore(target, steps, stop);
                else await target.Wait(settings.EnterDelay, stop);
                var previous = lastResult;
                await Do(target, steps.Submit, stop);
                // From here the code has been handed in, so count it even if the person pauses now.
                Finished(job, looks ? Result.Unknown : Result.NotRead);
                Busy("Entered " + now.Done + " of " + now.Total, "Waiting for the game's answer");
                if (looks)
                {
                    await ReadAnswer(target, steps, before, previous, stop);
                    if (strange.HasValue)
                    {
                        teaching = Teach.Colour;
                        Ask();
                        return;
                    }
                }
                else await target.Wait(settings.AnswerWait, stop);
                await CloseAnswer(target, steps, stop);
                misses = !looks || lastResult == Result.Passed ? 0 : misses + 1;
                if (settings.MissLimit > 0 && misses >= settings.MissLimit && queue.Count > 0)
                {
                    Say("Paused after " + misses + " codes without a pass", lastResult == Result.Failed
                        ? (job.Code.IsFor(job.Game)
                            ? "They may be dead or already redeemed, or SHiFT wants a break. Wait a while, then use Retry failed."
                            : "The last one is for another game, so " + Short(Box) + " may not take those. You can turn off Other games' codes.")
                        : "No red or blue was seen. Check the game, and if the menu looks right, use Teach menu again.",
                        "Press " + Hotkey + " to carry on");
                    return;
                }
            }
            Say("Done", looks ? now.Passed + " passed, " + now.Failed + " failed, " + now.Unknown + " unknown."
                : "All " + now.Done + " codes were entered. The game shows which ones it accepted.", "");
        }

        // Moves the overlay away from the answer's place, and gives the screen time to show what was under it.
        async Task ShowSpot(Target target, Step answer, CancellationToken stop)
        {
            clearOverlay(target.ToScreen(answer));
            await target.Wait(0.2m, stop);
        }

        // The pause before a code is redeemed, used to see how the answer's place looks without an answer.
        async Task<Colours> LookBefore(Target target, MenuSteps steps, CancellationToken stop)
        {
            await ShowSpot(target, steps.Answer, stop);
            var look = target.ColoursAt(steps.Answer);
            for (var left = settings.EnterDelay - 0.2m; left > 0; left -= 0.1m)
            {
                await target.Wait(Math.Min(left, 0.1m), stop);
                look = look.Most(target.ColoursAt(steps.Answer));
            }
            return look;
        }

        // Watches the answer's place for the set time, and up to twice as long while nothing shows. The last colour counts,
        // because a game may show "checking" before its answer. Leaves the result unknown when neither colour appears.
        async Task ReadAnswer(Target target, MenuSteps steps, Colours before, string previous, CancellationToken stop)
        {
            strange = null;
            clearOverlay(target.ToScreen(steps.Answer));
            // The answer to the previous code can still be there. Once it goes away, the same colour is a new answer.
            var leftover = (previous == Result.Passed || previous == Result.Failed) && steps.Colours.Shows(before, previous);
            var least = (long)(settings.AnswerWait * 1000);
            string candidate = null;
            double? oddBefore = null;
            var clock = Stopwatch.StartNew();
            while (clock.ElapsedMilliseconds < (lastResult == Result.Unknown ? 2 * least : least))
            {
                await target.Wait(0.1m, stop);
                var look = target.ColoursAt(steps.Answer);
                if (leftover && !steps.Colours.Shows(look, previous)) { before = look; leftover = false; }
                var read = steps.Colours.Read(before, look);
                if (read != null && read == candidate && read != lastResult) SetResult(read); // seen twice, so not a flash
                candidate = read;
                // Kept after it fades, so the person can still be asked about it.
                var odd = read == null ? look.NewHue(before) : null;
                if (odd.HasValue && oddBefore.HasValue) strange = odd;
                oddBefore = odd;
            }
            if (lastResult != Result.Unknown) strange = null;
        }

        async Task Do(Target target, Step step, CancellationToken stop)
        {
            if (step.Kind == "enter") await target.PressEnter(stop);
            if (step.Kind != "click") return;
            var box = target.ToScreen(step);
            clearOverlay(box);
            await target.Click(new Point(box.X + box.Width / 2, box.Y + box.Height / 2), stop);
        }

        // ---- Queue

        async Task Fill(bool download, CancellationToken stop)
        {
            now = new Progress();
            queue = null;
            Busy("Reading the code lists", download || CodeSource.Updated == null ? "Downloading from the community sites" : "");
            lists = await CodeSource.Load(download, stop);
            if (lists.Codes.Count == 0) throw new StopRun("No code list could be reached. Check your connection.");
            LineUp();
            preview = false;
            try { CodeSource.WriteCsv(lists, history); }
            catch (Exception e) { App.Log("codes.csv not written (open in Excel?): " + e.Message); }
        }

        // Picks the codes for the current choice that were not entered yet.
        void LineUp()
        {
            preview = true;
            var games = settings.InGame ? new List<string> { Box } : settings.Games;
            var platforms = settings.InGame ? new List<string> { store ?? "steam" } : settings.Platforms;
            var today = DateTime.UtcNow;
            var jobs = (from code in lists.Codes
                     where !code.IsExpired(today) && (settings.TryOldCodes || !code.IsStale(today))
                     from game in games
                     from platform in platforms
                     where code.Fits(settings.InGame ? settings.Game : game, platform)
                     orderby code.IsFor(game) ? 0 : 1 // the running game's own codes first
                     select new Job { Code = code, Game = game, Platform = platform }).ToList();
            listed = jobs.Count;
            queue = jobs.Where(j => !history.Has(j.Code.Code, j.Game, j.Platform)).ToList();
            now.Total = queue.Count;
            var updated = CodeSource.Updated;
            now.Note = string.Join(". ", lists.Problems.Concat(new[] { updated == null ? "Main list missing" : "List from " + updated.Value.ToString("d MMM, HH:mm") }));
        }

        void Finished(Job job, string result)
        {
            history.Add(job.Code.Code, job.Game, job.Platform, job.Code.Reward, result);
            last = job;
            lastResult = result;
            Count(result, 1);
            queue.Remove(job);
            now.Done++;
            now.Recent.Insert(0, Describe(job, result));
            if (now.Recent.Count > 2) now.Recent.RemoveAt(2);
        }

        // Changes the result of the code that was entered last.
        void SetResult(string result)
        {
            history.Mark(last.Code.Code, last.Game, last.Platform, result);
            Count(lastResult, -1);
            Count(result, 1);
            lastResult = result;
            now.Recent[0] = Describe(last, result);
            Busy("Entered " + now.Done + " of " + now.Total, "The code " + result);
        }

        void Count(string result, int change)
        {
            if (result == Result.Passed) now.Passed += change;
            if (result == Result.Failed) now.Failed += change;
            if (result == Result.Unknown) now.Unknown += change;
        }

        static string Describe(Job job, string result)
        {
            return (result == "" ? "" : char.ToUpperInvariant(result[0]) + result.Substring(1) + "  ") + job;
        }

        void Busy(string headline, string detail) { Report(headline, detail, "Press " + Hotkey + " to pause", true); }
        void Say(string headline, string detail, string help) { Report(headline, detail, help, false); }

        void Report(string headline, string detail, string help, bool busy)
        {
            var copy = now.Copy();
            copy.Headline = headline;
            copy.Detail = detail;
            copy.Help = help;
            copy.Busy = busy;
            copy.Teaching = busy ? Teach.Done : teaching;
            now.Problem = false; // only the message that was just shown is red
            report(copy);
        }
    }
}
