using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using FlaUI.Core.AutomationElements;
using FlaUI.Core.Definitions;
using FlaUI.Core.Input;
using FlaUI.Core.Tools;
using NUnit.Framework;
using NUnit.Framework.Interfaces;

namespace Lexplosion.E2E
{
    public enum NavigationMode { Normal, Reverse, Shuffle, Rapid }

    /// <summary>
    /// Exercises all navigation elements currently exposed by the application.
    /// Never invokes unknown buttons or commands with side effects.
    /// Each unavailable route is reported as SKIP rather than marked PASS.
    /// </summary>
    [TestFixture]
    [Apartment(ApartmentState.STA)]
    [NonParallelizable]
    [Category("E2E")]
    public sealed class LauncherNavigationE2ETests
    {
        private LauncherUiSession _session;
        private const int MaxActions = 250;

        [OneTimeSetUp]
        public void SetUp()
        {
            if (Environment.GetEnvironmentVariable("LEXPLOSION_E2E") != "1")
                Assert.Ignore("Set LEXPLOSION_E2E=1 to start live UI tests.");

            _session = LauncherUiSession.Start();
        }

        [TearDown]
        public void SaveDiagnostics()
        {
            if (_session == null) return;

            try
            {
                if (TestContext.CurrentContext.Result.Outcome.Status == TestStatus.Failed)
                    _session.CaptureFailure(TestContext.CurrentContext.Test.Name);
                _session.AttachReport();
                _session.CapturePerformanceLog();
            }
            catch (Exception e)
            {
                TestContext.Progress.WriteLine("E2E report error: " + e);
            }
        }

        [OneTimeTearDown]
        public void TearDown() => _session?.Dispose();

        [Test, Order(0)]
        public void InventoryAllVisibleControlsAndNavigation()
        {
            Window window = _session.WaitForMainWindow();
            var all = window.FindAllDescendants().Where(Visible).ToArray();
            var interactive = all.Where(e => e.ControlType == ControlType.Button ||
                e.ControlType == ControlType.RadioButton ||
                e.ControlType == ControlType.TabItem ||
                e.ControlType == ControlType.CheckBox ||
                e.ControlType == ControlType.ComboBox ||
                e.ControlType == ControlType.Hyperlink).ToArray();

            Assert.That(window.BoundingRectangle.Width, Is.GreaterThan(500),
                "Main window is hidden or too small to verify.");
            Assert.That(interactive.Length, Is.GreaterThan(0), "No interactive controls accessible.");

            foreach (var group in interactive.GroupBy(e => e.ControlType.ToString()))
                TestContext.Progress.WriteLine("E2E inventory " + group.Key + ": " + group.Count());

            int safe = interactive.Count(e => e.AutomationId.StartsWith("nav.", StringComparison.Ordinal));
            _session.Record("inventory", "interactive", 0, interactive.Length.ToString());
            _session.Record("inventory", "safe-nav", 0, safe.ToString());
            TestContext.Progress.WriteLine("Safe navigation IDs accessible: " + safe +
                ". Unmarked buttons were inventoried, NOT clicked.");
        }

        // Separate ordered NUnit cases ensure the performance budget runs
        // after every navigation mode, even across NUnit adapter versions.
        [Test, Order(20)]
        public void TraverseNormalNavigation() =>
            TraverseAvailableNavigationAndVerifyRenderedState(NavigationMode.Normal);

        [Test, Order(30)]
        public void TraverseReverseNavigation() =>
            TraverseAvailableNavigationAndVerifyRenderedState(NavigationMode.Reverse);

        [Test, Order(40)]
        public void TraverseShuffledNavigation() =>
            TraverseAvailableNavigationAndVerifyRenderedState(NavigationMode.Shuffle);

        private void TraverseAvailableNavigationAndVerifyRenderedState(NavigationMode mode)
        {
            var window = _session.WaitForMainWindow();
            var initial = SidebarIds(window);
            if (initial.Length == 0)
            {
                _session.Record("coverage.skip", "sidebar.not-accessible", 0, "SKIP");
                Assert.Ignore("No sidebar reachable: login, first-run wizard or unavailable content.");
            }

            var failures = new List<string>();
            var visited = new HashSet<string>(StringComparer.Ordinal);
            int actions = 0;
            int tabs = 0;

            foreach (string id in Order(initial, mode))
            {
                if (actions >= MaxActions) break;
                if (!TrySelectSidebar(id, mode, failures)) continue;
                visited.Add(id);
                actions++;

                // Re-discover tab groups after the new page has materialized.
                var visitedGroups = new HashSet<string>(StringComparer.Ordinal);
                TraverseTabGroups(mode, visitedGroups, failures, ref tabs, ref actions, 0);
            }

            foreach (string skipped in initial.Except(visited))
                _session.Record("coverage.skip", skipped, 0, "SKIP");

            _session.Record("coverage", mode.ToString(), actions, "sidebar=" + visited.Count + ".tabs=" + tabs);
            TestContext.Progress.WriteLine("E2E " + mode + " sidebar=" + visited.Count +
                "/" + initial.Length + ", tabs=" + tabs + ", failures=" + failures.Count);

            Assert.That(actions, Is.GreaterThan(0), "No navigation action executed.");
            Assert.That(failures, Is.Empty, string.Join(Environment.NewLine, failures));
        }

        [Test, Order(50)]
        public void RapidSwitchingPreservesTheFinalSelection()
        {
            var ids = SidebarIds(_session.WaitForMainWindow());
            if (ids.Length < 2)
            {
                _session.Record("coverage.skip", "rapid.sidebar", 0, "SKIP");
                Assert.Ignore("Need at least two accessible sidebar destinations.");
            }

            // No sleeps between actions. Test exactly the problem where
            // heavy page creation races with indicator motion.
            var sequence = new List<string>();
            for (int round = 0; round < 4; round++)
                sequence.AddRange(round % 2 == 0 ? ids : ids.Reverse());

            sequence = sequence.Take(60).ToList();
            Assert.That(_session.ActivateForInteraction(), Is.True,
                "Cannot safely dispatch rapid input: Lexplosion is not foreground.");

            // Cache mouse coordinates BEFORE timing the stress burst. UIA
            // element lookup took ~850 ms per action in the previous run and
            // prevented the test from actually issuing rapid clicks.
            var points = new Dictionary<string, Point>(StringComparer.Ordinal);
            var window = _session.WaitForMainWindow();
            foreach (string id in ids)
            {
                var target = FindSidebar(window, id);
                if (target != null && Visible(target) && target.TryGetClickablePoint(out var point))
                    points[id] = point;
            }

            if (points.Count < 2)
                Assert.Ignore("Fewer than two sidebar buttons have safe clickable coordinates.");

            var watch = Stopwatch.StartNew();
            string last = null;
            int clicked = 0;
            foreach (string id in sequence)
            {
                if (!points.TryGetValue(id, out var point)) continue;
                Mouse.LeftClick(point);
                last = id;
                clicked++;
            }
            watch.Stop();

            if (last == null) Assert.Ignore("No sidebar buttons available for stress test.");
            Assert.That(WaitSelected(() => FindSidebar(_session.WaitForMainWindow(), last),
                e => e.AsRadioButton().IsChecked, TimeSpan.FromSeconds(10)), Is.True,
                "Rapid clicking lost the last sidebar destination: " + last);

            AssertVisibleWindow();
            _session.Record("stress.sidebar", last, watch.ElapsedMilliseconds,
                "PASS.count=" + clicked);
            Thread.Sleep(420);
            _session.CaptureState("stress-sidebar-final-" + last, false);

            // Revisit every accessible sidebar section to stress its tab groups.
            int tested = 0;
            foreach (string sidebarId in ids)
            {
                var sidebar = FindSidebar(_session.WaitForMainWindow(), sidebarId);
                if (sidebar == null || !Visible(sidebar)) continue;
                sidebar.AsRadioButton().IsChecked = true;
                if (!WaitSelected(() => FindSidebar(_session.WaitForMainWindow(), sidebarId),
                    e => e.AsRadioButton().IsChecked, TimeSpan.FromSeconds(8))) continue;
                Thread.Sleep(200);

                foreach (string groupId in TabGroupIds(_session.WaitForMainWindow()))
                {
                    var items = TabIds(groupId);
                    if (items.Length < 2) continue;

                    var clicks = Enumerable.Range(0, 3).SelectMany(n =>
                        n % 2 == 0 ? items : items.Reverse()).ToArray();
                    var tabPoints = new Dictionary<string, Point>(StringComparer.Ordinal);
                    foreach (string tabId in items)
                    {
                        var target = FindTab(groupId, tabId);
                        if (target != null && Visible(target) &&
                            target.TryGetClickablePoint(out var point))
                            tabPoints[tabId] = point;
                    }

                    Assert.That(_session.ActivateForInteraction(), Is.True,
                        "Cannot safely dispatch rapid tab clicks: window not foreground.");
                    string final = null;
                    var timer = Stopwatch.StartNew();
                    foreach (string tabId in clicks)
                    {
                        if (!tabPoints.TryGetValue(tabId, out var point)) continue;
                        Mouse.LeftClick(point);
                        final = tabId;
                    }
                    timer.Stop();

                    if (final == null) continue;
                    bool isSelected = WaitSelected(() => FindTab(groupId, final),
                        e => e.AsTabItem().IsSelected, TimeSpan.FromSeconds(10));
                    _session.Record("stress.tabs", groupId + "." + final,
                        timer.ElapsedMilliseconds, isSelected ? "PASS" : "FAIL");
                    Assert.That(isSelected, Is.True, "Rapid tab selection lost " + groupId);
                    tested++;
                }
            }

            if (tested == 0)
                _session.Record("coverage.skip", "stress.tabs.unavailable", 0, "SKIP");
        }

        [Test, Order(55)]
        public void CatalogAndLibraryPublishTheSelectedPageOnEverySwitch()
        {
            var routes = new[]
            {
                new { Id = "nav.sidebar.Catalog", Page = "CatalogViewModel", View = "qa.page.catalog" },
                new { Id = "nav.sidebar.Library", Page = "LibraryViewModel", View = "qa.page.library" }
            };

            foreach (var route in routes)
            {
                if (FindSidebar(_session.WaitForMainWindow(), route.Id) == null)
                    Assert.Ignore("Catalog and Library must both be available.");
            }

            for (int i = 0; i < 8; i++)
            {
                var route = routes[i % routes.Length];
                var other = routes[(i + 1) % routes.Length];
                var sidebar = FindSidebar(_session.WaitForMainWindow(), route.Id);
                Assert.That(sidebar, Is.Not.Null);
                sidebar.AsRadioButton().IsChecked = true;

                Assert.That(WaitSelected(() => FindSidebar(_session.WaitForMainWindow(), route.Id),
                    e => e.AsRadioButton().IsChecked, TimeSpan.FromSeconds(5)), Is.True,
                    "Selected sidebar item did not update: " + route.Id);

                var rendered = Retry.WhileNull(() =>
                {
                    var content = _session.WaitForMainWindow().FindFirstDescendant(cf =>
                        cf.ByAutomationId("qa.content.main"));
                    if (content == null || !string.Equals(content.Name, route.Page, StringComparison.Ordinal))
                        return null;

                    var active = content.FindAllDescendants(cf => cf.ByAutomationId(route.View)).Any(Visible);
                    var inactive = content.FindAllDescendants(cf => cf.ByAutomationId(other.View)).Any(Visible);
                    return active && !inactive ? content : null;
                }, timeout: TimeSpan.FromSeconds(8),
                    interval: TimeSpan.FromMilliseconds(100), ignoreException: true).Result;

                Assert.That(rendered, Is.Not.Null,
                    "Sidebar selected " + route.Id + " but content did not reach " + route.Page);
            }
        }

        [Test, Order(12)]
        public void PartnerServersAlwaysShowContentOrExplicitLoadState()
        {
            var window = _session.WaitForMainWindow();
            var sidebar = FindSidebar(window, "nav.sidebar.Multiplayer");
            if (sidebar == null || !Visible(sidebar))
                Assert.Ignore("Multiplayer sidebar is unavailable in this fixture.");

            sidebar.AsRadioButton().IsChecked = true;
            var group = Retry.WhileNull(() =>
                _session.WaitForMainWindow().FindFirstDescendant(cf =>
                    cf.ByAutomationId("nav.group.multiplayer")),
                timeout: TimeSpan.FromSeconds(8),
                interval: TimeSpan.FromMilliseconds(150),
                ignoreException: true).Result;
            if (group == null || !Visible(group))
                Assert.Ignore("Multiplayer tabs are restricted for this account.");

            var tab = FindTab("nav.group.multiplayer", "nav.tab.PartnerServers");
            Assert.That(tab, Is.Not.Null, "Partner servers tab is missing.");
            tab.AsTabItem().Select();

            var content = Retry.WhileNull(() =>
                _session.WaitForMainWindow().FindFirstDescendant(cf =>
                    cf.ByAutomationId("nav.content.partner-servers")),
                timeout: TimeSpan.FromSeconds(8),
                interval: TimeSpan.FromMilliseconds(150),
                ignoreException: true).Result;
            Assert.That(content != null && Visible(content), Is.True,
                "PartnerServers tab is selected, but its content was not rendered.");

            var watch = Stopwatch.StartNew();
            while (watch.Elapsed < TimeSpan.FromSeconds(15))
            {
                window = _session.WaitForMainWindow();
                foreach (var stateId in new[]
                {
                    "nav.open.server",
                    "nav.status.partner-servers.empty",
                    "nav.status.partner-servers.error"
                })
                {
                    var state = window.FindFirstDescendant(cf => cf.ByAutomationId(stateId));
                    if (state != null && Visible(state))
                    {
                        _session.Record("partner-servers", stateId, watch.ElapsedMilliseconds, "PASS");
                        return;
                    }
                }
                Thread.Sleep(150);
            }

            Assert.Fail("PartnerServers displayed no cards, empty state or error after 15s.");
        }

        [Test, Order(1000)]
        public void DispatcherPerformanceDoesNotExceedQaBudget()
        {
            // An actual profiler is still needed to attribute CPU stacks.
            // This test makes missing QA data and severe UI starvation visible
            // as failures, not just interesting numbers in an attachment.
            Thread.Sleep(200);
            _session.CapturePerformanceLog();
            string report = Path.Combine(_session.ArtifactsDirectory, "performance-summary.txt");
            Assert.That(File.Exists(report), Is.True, "Missing performance report.");

            var lines = File.ReadAllLines(report);
            string status = lines.FirstOrDefault(l => l.StartsWith("Telemetry status: "));
            Assert.That(status, Is.EqualTo("Telemetry status: AVAILABLE"),
                "No QA data collected. Launch Lexplosion with LEXPLOSION_QA=1.");

            string probe = lines.FirstOrDefault(l => l.StartsWith("Input probe status: "));
            Assert.That(probe, Is.EqualTo("Input probe status: ACTIVE"),
                "UI input latency monitor did not run. Update/restart the launcher with LEXPLOSION_QA=1.");

            // Input-priority scheduling delay is the budget metric. Background
            // DispatcherTimer lateness is still reported for comparison but
            // can be inflated by test inspection and normal rendering traffic.
            double threshold = ReadBudget("LEXPLOSION_E2E_MAX_INPUT_LAG_MS", 700);
            string worst = lines.FirstOrDefault(l => l.StartsWith("UI input lag max ms: "));
            var raw = (worst ?? "").Replace("UI input lag max ms: ", "");
            if (raw == "n/a")
            {
                _session.Record("performance.budget", "ui.input.lag", 0, "PASS.no-delays-above-150ms");
                return;
            }

            Assert.That(double.TryParse(raw, NumberStyles.Float,
                CultureInfo.InvariantCulture, out double maxLag), Is.True);
            _session.Record("performance.budget", "ui.input.lag",
                (long)Math.Ceiling(maxLag), maxLag <= threshold ? "PASS" : "FAIL");
            Assert.That(maxLag, Is.LessThanOrEqualTo(threshold),
                "UI input-priority queue latency exceeded " + threshold +
                " ms. Check attached ui-performance.log and performance-summary.txt.");
        }

        private static double ReadBudget(string envKey, double fallback)
        {
            string raw = Environment.GetEnvironmentVariable(envKey);
            return double.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture,
                out double value) && value >= 0 ? value : fallback;
        }

        [Test, Order(10)]
        public void OpenReachableInstanceAndServerProfiles()
        {
            var failures = new List<string>();
            int visited = 0;

            // Only explicitly tagged safe entry points are allowed here.
            foreach (var route in new[]
            {
                new { Sidebar = "nav.sidebar.Library", Entry = "nav.open.instance",
                    Back = "nav.back.instance", Name = "instance.library" },
                new { Sidebar = "nav.sidebar.Catalog", Entry = "nav.open.instance",
                    Back = "nav.back.instance", Name = "instance.catalog" },
                new { Sidebar = "nav.sidebar.Multiplayer", Entry = "nav.open.server",
                    Back = "nav.back.server", Name = "server.multiplayer" }
            })
            {
                try
                {
                    var window = _session.WaitForMainWindow();
                    var sidebar = FindSidebar(window, route.Sidebar);
                    if (sidebar == null || !Visible(sidebar))
                    {
                        _session.Record("coverage.skip", route.Name, 0, "SKIP.no-sidebar");
                        continue;
                    }

                    sidebar.AsRadioButton().IsChecked = true;
                    if (!WaitSelected(() => FindSidebar(_session.WaitForMainWindow(), route.Sidebar),
                        e => e.AsRadioButton().IsChecked, TimeSpan.FromSeconds(8)))
                        throw new TimeoutException("Unable to reach " + route.Sidebar);

                    Thread.Sleep(450);
                    if (route.Entry == "nav.open.server")
                    {
                        var tab = FindTab("nav.group.multiplayer", "nav.tab.PartnerServers");
                        if (tab == null)
                        {
                            _session.Record("coverage.skip", route.Name, 0, "SKIP.no-server-tab");
                            continue;
                        }
                        tab.AsTabItem().Select();
                        Thread.Sleep(450);
                    }

                    var entry = _session.WaitForMainWindow().FindFirstDescendant(cf =>
                        cf.ByAutomationId(route.Entry));
                    if (entry == null || !Visible(entry))
                    {
                        _session.Record("coverage.skip", route.Name, 0, "SKIP.no-cards");
                        continue;
                    }

                    var watch = Stopwatch.StartNew();
                    // For instances this is the logo Grid with a MouseDown handler;
                    // for servers this is a Button with OpenServerPageCommand.
                    entry.Click();
                    var back = Retry.WhileNull(() =>
                        _session.WaitForMainWindow().FindFirstDescendant(cf =>
                            cf.ByAutomationId(route.Back)),
                        timeout: TimeSpan.FromSeconds(10),
                        interval: TimeSpan.FromMilliseconds(150),
                        ignoreException: true).Result;
                    if (back == null || !Visible(back))
                        throw new TimeoutException("Profile did not open: " + route.Name);

                    Thread.Sleep(450);
                    AssertVisibleWindow();
                    watch.Stop();
                    _session.Record("navigation.profile", route.Name, watch.ElapsedMilliseconds, "PASS");
                    _session.CaptureState("profile-" + route.Name, true);

                    int tabs = 0;
                    int actions = 0;
                    TraverseTabGroups(NavigationMode.Normal,
                        new HashSet<string>(StringComparer.Ordinal), failures,
                        ref tabs, ref actions, 0);
                    if (route.Name == "instance.library")
                        ExerciseAddonDetails(failures);

                    visited++;
                }
                catch (Exception ex)
                {
                    failures.Add(route.Name + ": " + ex.Message);
                    _session.Record("navigation.profile", route.Name, 0,
                        "FAIL." + ex.GetType().Name);
                }
                finally
                {
                    // Return only through explicitly tagged Back controls.
                    var current = _session.FindMainWindow();
                    var back = current?.FindFirstDescendant(cf =>
                        cf.ByAutomationId(route.Back));
                    if (back != null && Visible(back))
                    {
                        try { back.AsButton().Invoke(); }
                        catch (Exception ex)
                        {
                            failures.Add(route.Name + ".back: " + ex.Message);
                        }
                    }
                }
            }

            _session.Record("coverage", "profile", visited, "visited");
            if (visited == 0 && failures.Count == 0)
                Assert.Ignore("No safely openable instance/server profiles in current fixture.");

            Assert.That(failures, Is.Empty, string.Join(Environment.NewLine, failures));
        }

        private bool TrySelectSidebar(string id, NavigationMode mode, List<string> failures)
        {
            try
            {
                var target = FindSidebar(_session.WaitForMainWindow(), id);
                if (target == null || !Visible(target))
                {
                    _session.Record("coverage.skip", id, 0, "SKIP");
                    return false;
                }

                var watch = Stopwatch.StartNew();
                target.AsRadioButton().IsChecked = true;
                bool selected = WaitSelected(() => FindSidebar(_session.WaitForMainWindow(), id),
                    e => e.AsRadioButton().IsChecked, TimeSpan.FromSeconds(8));
                if (!selected) throw new TimeoutException("Sidebar not selected: " + id);
                watch.Stop();
                // The selection measurement excludes UIA tree inspection and
                // the deliberate animation-settle delay.
                _session.Record("navigation.sidebar", id, watch.ElapsedMilliseconds, "PASS");
                Stabilize(mode);
                AssertVisibleWindow(mode == NavigationMode.Normal);
                if (mode == NavigationMode.Normal)
                    _session.CaptureState("sidebar-" + id, true);
                return true;
            }
            catch (Exception ex)
            {
                failures.Add(id + ": " + ex.Message);
                _session.Record("navigation.sidebar", id, 0, "FAIL." + ex.GetType().Name);
                return false;
            }
        }

        private void TraverseTabGroups(NavigationMode mode, HashSet<string> visitedGroups,
            List<string> failures, ref int tabs, ref int actions, int depth)
        {
            if (depth >= 4 || actions >= MaxActions) return;

            foreach (string groupId in TabGroupIds(_session.WaitForMainWindow()))
            {
                if (!visitedGroups.Add(groupId)) continue;
                _session.Record("coverage.group", groupId, 0, "DISCOVERED");
                var ids = TabIds(groupId);
                if (ids.Length == 0)
                {
                    _session.Record("coverage.skip", groupId, 0, "SKIP");
                    continue;
                }

                foreach (string id in Order(ids, mode))
                {
                    if (actions >= MaxActions) break;
                    try
                    {
                        var tab = FindTab(groupId, id);
                        if (tab == null || !Visible(tab))
                        {
                            _session.Record("coverage.skip", groupId + "." + id, 0, "SKIP");
                            continue;
                        }

                        var watch = Stopwatch.StartNew();
                        tab.AsTabItem().Select();
                        bool selected = WaitSelected(() => FindTab(groupId, id),
                            e => e.AsTabItem().IsSelected, TimeSpan.FromSeconds(8));
                        if (!selected) throw new TimeoutException("Tab not selected: " + groupId + "." + id);
                        watch.Stop();
                        _session.Record("navigation.tab", groupId + "." + id,
                            watch.ElapsedMilliseconds, "PASS");
                        Stabilize(mode);
                        AssertVisibleWindow(mode == NavigationMode.Normal);
                        tabs++;
                        actions++;
                        if (mode == NavigationMode.Normal)
                            _session.CaptureState("tab-" + groupId + "-" + id, true);

                        if (mode == NavigationMode.Normal &&
                            (id == "nav.tab.Gallery" || id == "nav.tab.AddonDetailsGallery"))
                        {
                            ExerciseGallery(groupId);
                        }

                        // Newly revealed nested tab groups receive their own pass.
                        TraverseTabGroups(mode, visitedGroups, failures, ref tabs, ref actions, depth + 1);
                    }
                    catch (Exception ex)
                    {
                        failures.Add(groupId + "/" + id + ": " + ex.Message);
                        _session.Record("navigation.tab", groupId + "." + id, 0,
                            "FAIL." + ex.GetType().Name);
                    }
                }
            }
        }

        /// <summary>
        /// Exercises the reachable repository without installing or removing addons.
        /// </summary>
        private void ExerciseAddonDetails(List<string> failures)
        {
            const string route = "addon.details";
            var sidebar = FindSidebar(_session.WaitForMainWindow(), "nav.sidebar.Addons");
            if (sidebar == null || !Visible(sidebar))
            {
                _session.Record("coverage.skip", route, 0, "SKIP.no-addons-page");
                return;
            }

            try
            {
                sidebar.AsRadioButton().IsChecked = true;
                var market = WaitVisible("nav.open.addon-repository", 8);
                Assert.That(market, Is.Not.Null, "Repository entry did not render.");
                market.AsButton().Invoke();
                Assert.That(WaitVisible("nav.back.addon-repository", 10), Is.Not.Null,
                    "Addon repository did not open.");

                var entry = WaitVisible("addon.catalog.open-details", 15);
                if (entry == null)
                {
                    _session.Record("coverage.skip", route, 0, "SKIP.no-projects");
                    return;
                }

                entry.AsButton().Invoke();
                Assert.That(WaitVisible("nav.back.addon-details", 10), Is.Not.Null,
                    "Addon details did not open.");

                const string groupId = "nav.group.addon.details";
                Assert.That(WaitVisible(groupId, 8), Is.Not.Null, "Addon details tabs did not render.");
                var tabs = TabIds(groupId);
                Assert.That(tabs, Does.Contain("nav.tab.AddonDetailsDescription"));
                Assert.That(tabs, Does.Contain("nav.tab.AddonDetailsGallery"));
                Assert.That(tabs, Does.Contain("nav.tab.AddonDetailsVersions"));

                int failureCount = failures.Count;
                int tabCount = 0;
                int actions = 0;
                TraverseTabGroups(NavigationMode.Normal, new HashSet<string>(StringComparer.Ordinal),
                    failures, ref tabCount, ref actions, 0);
                Assert.That(failures.Count, Is.EqualTo(failureCount), "Addon tab traversal failed.");
                Assert.That(tabCount, Is.GreaterThanOrEqualTo(3));

                var description = FindTab(groupId, "nav.tab.AddonDetailsDescription");
                Assert.That(description, Is.Not.Null);
                description.AsTabItem().Select();
                Assert.That(WaitSelected(() => FindTab(groupId, "nav.tab.AddonDetailsDescription"),
                    e => e.AsTabItem().IsSelected, TimeSpan.FromSeconds(8)), Is.True);

                FindVisibleById("nav.back.addon-details").AsButton().Invoke();
                Assert.That(WaitHidden("nav.back.addon-details"), Is.True, "Addon details did not close.");
                Assert.That(WaitVisible("addon.catalog.open-details", 8), Is.Not.Null,
                    "Repository did not return to its catalog.");
                _session.Record("navigation.addon-details", route, 0, "PASS");
            }
            finally
            {
                FindVisibleById("nav.back.addon-details")?.AsButton().Invoke();
                FindVisibleById("nav.back.addon-repository")?.AsButton().Invoke();
            }
        }

        /// <summary>
        /// Verifies the shared viewer, navigation controls and reopening.
        /// Empty galleries are explicitly skipped.
        /// </summary>
        private void ExerciseGallery(string groupId)
        {
            Assert.That(WaitVisible("gallery.images", 8), Is.Not.Null,
                "Gallery tab was selected, but the image list did not render.");

            var thumbnail = WaitVisible("gallery.open", 12);
            if (thumbnail == null)
            {
                _session.Record("coverage.skip", groupId + ".gallery-preview", 0, "SKIP.no-thumbnails");
                return;
            }

            try
            {
                thumbnail.AsButton().Invoke();
                Assert.That(WaitVisible("gallery.close", 8), Is.Not.Null, "Gallery viewer did not open.");
                var position = WaitVisible("gallery.position", 8);
                Assert.That(position, Is.Not.Null, "Gallery position is not visible.");
                string initial = position.Name;
                Assert.That(initial, Is.Not.Empty);

                var next = FindVisibleById("gallery.next");
                var previous = FindVisibleById("gallery.previous");
                if (next != null || previous != null)
                {
                    bool forward = next != null;
                    (next ?? previous).AsButton().Invoke();
                    Assert.That(WaitSelected(() => FindVisibleById("gallery.position"),
                        e => e.Name != initial, TimeSpan.FromSeconds(5)), Is.True,
                        "Gallery position did not change.");

                    var reverse = WaitVisible(forward ? "gallery.previous" : "gallery.next", 5);
                    Assert.That(reverse, Is.Not.Null, "Reverse gallery navigation is unavailable.");
                    reverse.AsButton().Invoke();
                    Assert.That(WaitSelected(() => FindVisibleById("gallery.position"),
                        e => e.Name == initial, TimeSpan.FromSeconds(5)), Is.True,
                        "Gallery did not return to the original image.");
                }

                FindVisibleById("gallery.close").AsButton().Invoke();
                Assert.That(WaitHidden("gallery.close"), Is.True, "Gallery viewer did not close.");

                var reopened = WaitVisible("gallery.open", 8);
                Assert.That(reopened, Is.Not.Null, "Gallery thumbnails disappeared after closing.");
                reopened.AsButton().Invoke();
                var close = WaitVisible("gallery.close", 8);
                Assert.That(close, Is.Not.Null, "Gallery viewer did not reopen.");
                close.AsButton().Invoke();
                Assert.That(WaitHidden("gallery.close"), Is.True, "Reopened viewer did not close.");

                _session.Record("navigation.gallery", groupId + ".gallery-preview", 0, "PASS");
            }
            finally
            {
                FindVisibleById("gallery.close")?.AsButton().Invoke();
            }
        }

        private AutomationElement FindVisibleById(string id)
        {
            return _session.WaitForMainWindow().FindAllDescendants(cf => cf.ByAutomationId(id))
                .FirstOrDefault(Visible);
        }

        private AutomationElement WaitVisible(string id, int seconds)
        {
            return Retry.WhileNull(() => FindVisibleById(id), timeout: TimeSpan.FromSeconds(seconds),
                interval: TimeSpan.FromMilliseconds(150), ignoreException: true).Result;
        }

        private bool WaitHidden(string id)
        {
            return Retry.WhileNull(() => FindVisibleById(id) == null ? _session.FindMainWindow() : null,
                timeout: TimeSpan.FromSeconds(8), interval: TimeSpan.FromMilliseconds(150),
                ignoreException: true).Result != null;
        }

        private static IEnumerable<string> Order(string[] values, NavigationMode mode)
        {
            if (mode == NavigationMode.Reverse) return values.Reverse();
            if (mode != NavigationMode.Shuffle) return values;

            // Stable seed, so failures are reproducible.
            var random = new Random(170728);
            return values.OrderBy(_ => random.Next()).ToArray();
        }

        private static void Stabilize(NavigationMode mode)
        {
            // Let the 260 ms indicator and 380 ms page transition reach
            // their final layout BEFORE structural checks / screenshots.
            Thread.Sleep(mode == NavigationMode.Normal ? 420 : 80);
        }

        private static bool WaitSelected(Func<AutomationElement> find,
            Func<AutomationElement, bool> predicate, TimeSpan timeout)
        {
            return Retry.WhileNull(() =>
            {
                var element = find();
                return element != null && Visible(element) && predicate(element) ? element : null;
            }, timeout: timeout, interval: TimeSpan.FromMilliseconds(75),
                ignoreException: true).Result != null;
        }

        private void AssertVisibleWindow(bool inspectAccessibility = false)
        {
            var window = _session.WaitForMainWindow();
            var bounds = window.BoundingRectangle;
            Assert.That(bounds.Width, Is.GreaterThan(500), "Window width collapsed.");
            Assert.That(bounds.Height, Is.GreaterThan(300), "Window height collapsed.");
            Assert.That(window.IsOffscreen, Is.False, "Main window became offscreen.");
            // Full UIA traversal is expensive and can itself delay the
            // Dispatcher. Run it only in the standard (non-stress) scenario.
            if (!inspectAccessibility) return;

            // Structural checks are not pixel-perfect proof of layout quality.
            var descendants = window.FindAllDescendants();
            Assert.That(descendants.Count(Visible), Is.GreaterThan(5),
                "New page has almost no accessible visuals.");

            var hosts = descendants.Where(e => e.AutomationId != null &&
                e.AutomationId.StartsWith("qa.content.", StringComparison.Ordinal)).ToArray();
            if (hosts.Length == 0)
            {
                _session.Record("render.content", "uia-hosts", 0, "UNVERIFIED.no-peers");
                return;
            }

            Assert.That(hosts.Any(h => Visible(h) &&
                h.BoundingRectangle.Width > 40 && h.BoundingRectangle.Height > 40),
                Is.True, "Content host collapsed or is no longer visible.");
            _session.Record("render.content", "uia-hosts", 0, "PASS");
        }

        private static string[] SidebarIds(Window window)
        {
            return window.FindAllDescendants(cf => cf.ByControlType(ControlType.RadioButton))
                .Where(Visible).Select(e => e.AutomationId)
                .Where(s => s.StartsWith("nav.sidebar.", StringComparison.Ordinal))
                .Distinct(StringComparer.Ordinal).ToArray();
        }

        private string[] TabGroupIds(Window window)
        {
            return window.FindAllDescendants(cf => cf.ByControlType(ControlType.Tab))
                .Where(Visible).Select(e => e.AutomationId)
                .Where(s => s.StartsWith("nav.group.", StringComparison.Ordinal))
                .Distinct(StringComparer.Ordinal).ToArray();
        }

        private string[] TabIds(string groupId)
        {
            var group = FindTabGroup(groupId);
            if (group == null) return new string[0];
            return group.FindAllDescendants(cf => cf.ByControlType(ControlType.TabItem))
                .Where(Visible).Select(e => e.AutomationId)
                .Where(s => s.StartsWith("nav.tab.", StringComparison.Ordinal))
                .Distinct(StringComparer.Ordinal).ToArray();
        }

        private AutomationElement FindTabGroup(string id)
        {
            return _session.WaitForMainWindow().FindFirstDescendant(cf =>
                cf.ByAutomationId(id).And(cf.ByControlType(ControlType.Tab)));
        }

        private AutomationElement FindSidebar(Window window, string id)
        {
            return window.FindFirstDescendant(cf => cf.ByAutomationId(id)
                .And(cf.ByControlType(ControlType.RadioButton)));
        }

        private AutomationElement FindTab(string groupId, string tabId)
        {
            var group = FindTabGroup(groupId);
            return group?.FindFirstDescendant(cf => cf.ByAutomationId(tabId)
                .And(cf.ByControlType(ControlType.TabItem)));
        }

        private static bool Visible(AutomationElement element)
        {
            try
            {
                return element.IsEnabled && !element.IsOffscreen &&
                    element.BoundingRectangle.Width > 1 && element.BoundingRectangle.Height > 1;
            }
            catch (Exception)
            {
                // WPF can destroy/recreate the UIA peer during a transition.
                return false;
            }
        }
    }
}
