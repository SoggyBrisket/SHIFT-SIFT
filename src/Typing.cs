// The queue of codes and the two ways to enter them: by itself in a game's SHiFT menu, or one press at a time on the website.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace ShiftKey
{
    public enum Teach { Done, Box, Submit, Close }

    // How one step of a game's menu is done: "click" at a place in the window, "enter", or "none".
    public class Step
    {
        public string Kind = "none";
        public float X, Y;
    }

    public class MenuSteps
    {
        public Step Box, Submit, Close;
        public bool Complete { get { return Box != null && Submit != null && Close != null; } }
    }

    public class Progress
    {
        public string Headline = "", Detail = "", Help = "", Note = "";
        public int Done, Total;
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

    // One code for one game on one platform.
    public class Job
    {
        public CodeEntry Code;
        public string Game, Platform;
        public string Where { get { return Catalog.NameOf(Catalog.Games, Game) + " on " + Catalog.NameOf(Catalog.Platforms, Platform); } }
        public override string ToString() { return Code.Code + (Code.Reward == "" ? "" : "  " + Code.Reward); }
    }

    public class Typist
    {
        readonly Settings settings;
        readonly Action<Progress> report;
        readonly Action<Point> clearOverlay;
        readonly History history = new History();
        Progress now = new Progress();
        List<Job> queue;
        Job last;
        string store;
        int listed; // codes for the current choice, used ones included
        Teach teaching = Teach.Done;
        MenuSteps lesson;

        // clearOverlay moves the overlay out of the way when it covers a place about to be clicked.
        public Typist(Settings settings, Action<Progress> report, Action<Point> clearOverlay)
        {
            this.settings = settings;
            this.report = report;
            this.clearOverlay = clearOverlay;
        }

        string Hotkey { get { return Settings.Describe(settings.Hotkey); } }

        string Choice { get { return settings.InGame ? Catalog.NameOf(Catalog.Games, settings.Game) : "the website"; } }

        public void ShowMenu()
        {
            if (teaching != Teach.Done) { Ask(); return; }
            Say("Ready", settings.InGame
                ? "Open the code box: " + Catalog.MenuOf(settings.Game) + "." : "Click the code box on the SHiFT website.",
                "Press " + Hotkey + " to start");
        }

        // After a change of game, mode or settings.
        public void Changed()
        {
            queue = null;
            teaching = Teach.Done;
            now = new Progress();
            ShowMenu();
        }

        public void ForgetSteps()
        {
            settings.Menus.Remove(settings.Game);
            settings.Save();
            teaching = Teach.Done;
            ShowMenu();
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
            Finished(queue[0], "Skipped ");
            ShowMenu();
        }

        public void Repeat()
        {
            if (last == null || queue == null || queue.Contains(last)) return;
            var again = last;
            queue.Insert(0, again);
            history.Remove(u => u.Code == again.Code.Code && u.Game == again.Game && u.Platform == again.Platform);
            now.Done--;
            if (now.Recent.Count > 0) now.Recent.RemoveAt(0);
            ShowMenu();
        }

        public async Task Update(CancellationToken stop)
        {
            try
            {
                teaching = Teach.Done;
                await Fill(true, stop);
                Say("Lists updated", queue.Count + " codes left for " + Choice + ".",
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
                if (queue == null || queue.Count == 0) await Fill(false, stop);
                if (queue.Count == 0)
                {
                    if (listed == 0) Say("No codes for this", "The lists have no current codes for " + Choice + ". Try Update codes later.", "");
                    else Say("No codes left", "Every code on the list was already entered. Try Update codes, or put some back with Used codes.", "");
                    return;
                }
                if (!settings.InGame) await TypeOnPage(target, stop);
                else if (teaching != Teach.Done) await Learn(target, choice, stop);
                else if (Steps != null) await EnterAll(target, stop);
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
                return settings.Menus.TryGetValue(settings.Game, out steps) && steps != null && steps.Complete ? steps : null;
            }
        }

        void DetectGame(Target target)
        {
            if (target.IsBrowser) throw new StopRun("A browser is in front. Switch to the game, or choose Website below.");
            var name = target.ProcessName.ToLowerInvariant();
            var game = name.Contains("borderlands4") ? "oak2" : name.Contains("borderlands3") ? "oak" : name.Contains("borderlands2") ? "willow2"
                : name.Contains("presequel") ? "cork" : name.Contains("borderlandsgoty") ? "mopane" : name.Contains("wonderlands") ? "daffodil" : null;
            var from = target.Store ?? (settings.Platforms.Contains("epic") && !settings.Platforms.Contains("steam") ? "epic" : "steam");
            if ((game == null || game == settings.Game) && from == store) return;
            store = from;
            queue = null;
            teaching = Teach.Done;
            if (game == null || game == settings.Game) return;
            settings.Game = game;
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
            Finished(job, "");
            Say("Typed " + now.Done + " of " + now.Total, "Redeem it for " + job.Where + (queue.Count == 0 ? ". That was the last one."
                : ", then click the code box again."), queue.Count == 0 ? "" : "Press " + Hotkey + " for the next code");
        }

        // ---- Game: the first code teaches the menu, the rest follow by themselves.

        void Ask()
        {
            if (teaching == Teach.Box)
                Say("Teach me this menu: 1 of 3", "Point the mouse at the code box: " + Catalog.MenuOf(settings.Game) + ".", "Press " + Hotkey + " while pointing");
            else if (teaching == Teach.Submit)
                Say("Teach me this menu: 2 of 3", "Point at the button that redeems the code. Or choose Enter below if that key does it.", "Press " + Hotkey + " while pointing");
            else
                Say("Teach me this menu: 3 of 3", "Wait for the game's answer. Point at the button that closes it, or choose below.", "Press " + Hotkey + " while pointing");
        }

        async Task Learn(Target target, string choice, CancellationToken stop)
        {
            var step = new Step { Kind = choice ?? "click" };
            if (choice == null)
            {
                var share = target.MouseShare();
                step.X = share.X;
                step.Y = share.Y;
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
                await Do(target, step, stop);
                teaching = Teach.Close;
                Ask();
            }
            else
            {
                lesson.Close = step;
                await Do(target, step, stop);
                settings.Menus[settings.Game] = lesson;
                settings.Save();
                teaching = Teach.Done;
                Finished(job, "");
                Say("Menu learned", queue.Count == 0 ? "That was the only code." : "Check that the code box is showing again.",
                    queue.Count == 0 ? "" : "Press " + Hotkey + " to enter the other " + queue.Count);
            }
        }

        async Task EnterAll(Target target, CancellationToken stop)
        {
            var steps = Steps;
            while (queue.Count > 0)
            {
                var job = queue[0];
                Busy("Entering " + (now.Done + 1) + " of " + now.Total, job.ToString());
                await Do(target, steps.Box, stop);
                await target.Wait(0.4m, stop);
                await target.TypeInGame(job.Code.Code, stop);
                await target.Wait(settings.EnterDelay, stop);
                await Do(target, steps.Submit, stop);
                // From here the code has been handed in, so count it even if the person pauses now.
                Finished(job, "");
                Busy("Entered " + now.Done + " of " + now.Total, "Waiting for the game's answer");
                await target.Wait(settings.AnswerWait, stop);
                await Do(target, steps.Close, stop);
                await target.Wait(1, stop);
            }
            Say("Done", "All " + now.Done + " codes were entered. The game shows which ones it accepted.", "");
        }

        async Task Do(Target target, Step step, CancellationToken stop)
        {
            if (step.Kind == "enter") await target.PressEnter(stop);
            if (step.Kind != "click") return;
            var at = target.ToScreen(new PointF(step.X, step.Y));
            clearOverlay(at);
            await target.Click(at, stop);
        }

        // ---- Queue

        async Task Fill(bool download, CancellationToken stop)
        {
            now = new Progress();
            queue = null;
            Busy("Reading the code lists", download || CodeSource.Updated == null ? "Downloading from the community sites" : "");
            var list = await CodeSource.Load(download, stop);
            if (list.Codes.Count == 0) throw new StopRun("No code list could be reached. Check your connection.");
            var games = settings.InGame ? new List<string> { settings.Game } : settings.Games;
            var platforms = settings.InGame ? new List<string> { store ?? "steam" } : settings.Platforms;
            var today = DateTime.UtcNow;
            var jobs = (from code in list.Codes
                     where !code.IsExpired(today) && (settings.TryOldCodes || !code.IsStale(today))
                     from game in games
                     from platform in platforms
                     where code.Fits(game, platform)
                     select new Job { Code = code, Game = game, Platform = platform }).ToList();
            listed = jobs.Count;
            queue = jobs.Where(j => !history.Has(j.Code.Code, j.Game, j.Platform)).ToList();
            now.Total = queue.Count;
            now.Note = string.Join(". ", new[] { "List from " + CodeSource.Updated.Value.ToString("d MMM, HH:mm") }.Concat(list.Problems));
            try { CodeSource.WriteCsv(list, history); }
            catch (Exception e) { App.Log("codes.csv not written (open in Excel?): " + e.Message); }
        }

        void Finished(Job job, string prefix)
        {
            history.Add(job.Code.Code, job.Game, job.Platform, job.Code.Reward);
            last = job;
            queue.Remove(job);
            now.Done++;
            now.Recent.Insert(0, prefix + job);
            if (now.Recent.Count > 2) now.Recent.RemoveAt(2);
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
