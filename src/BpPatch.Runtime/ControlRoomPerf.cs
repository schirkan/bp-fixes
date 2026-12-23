using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Reflection;
using System.Windows.Forms;

namespace BpPatch.Runtime.Plugin
{
    /// <summary>
    /// Fix 03: Control Room - langer Render und Flackern.
    ///
    /// Zwei Aufgaben:
    /// 1) Repaint buendeln: der Refresh-Pfad baut die Knoten ohne BeginUpdate/EndUpdate
    ///    auf -> jeder Knoten loest ein Repaint aus (bei 200 Queues 200 Repaints).
    ///    Der Hook kapselt den Refresh in BeginUpdate/EndUpdate.
    /// 2) Messen: Dauer und Knotenzahl von OnLoad, Queue-Baumaufbau (hx) und RefreshView
    ///    werden protokolliert (Logformat wie bei Fix 01).
    /// </summary>
    public static class ControlRoomPerf
    {
        private sealed class State
        {
            public Stopwatch Load;
            public Stopwatch Tree;
            public Stopwatch Refresh;
            public int Depth;
        }

        private static readonly Dictionary<object, State> _states = new Dictionary<object, State>();
        private static readonly object _sync = new object();

        /// <summary>Beginn des Tab-Aufbaus (ctlControlRoom.OnLoad).</summary>
        public static void OnLoadStart(object control)
        {
            try
            {
                var state = GetState(control);
                state.Load = Stopwatch.StartNew();
            }
            catch { }
        }

        /// <summary>Ende des Tab-Aufbaus: Dauer und Knotenzahl protokollieren.</summary>
        public static void OnLoadEnd(object control)
        {
            try
            {
                var state = GetState(control);
                if (state.Load != null) state.Load.Stop();
                Log("ControlRoom geladen: Dauer=" + Millis(state.Load) + " ms " + DescribeNodes(control));
            }
            catch { }
        }

        /// <summary>Beginn des Queue-Baumaufbaus (hx).</summary>
        public static void OnQueueTreeStart(object control)
        {
            try
            {
                var state = GetState(control);
                state.Tree = Stopwatch.StartNew();
            }
            catch { }
        }

        /// <summary>Ende des Queue-Baumaufbaus: Dauer und Knotenzahl protokollieren.</summary>
        public static void OnQueueTreeEnd(object control)
        {
            try
            {
                var state = GetState(control);
                if (state.Tree != null) state.Tree.Stop();
                Log("ControlRoom Queue-Baum: Dauer=" + Millis(state.Tree) + " ms " + DescribeNodes(control));
            }
            catch { }
        }

        /// <summary>
        /// Beginn des Refresh: Repaint-Sperre setzen. Der Aufrufer (RefreshView) faengt
        /// Ausnahmen selbst ab, deshalb wird das Ende immer erreicht.
        /// </summary>
        public static void OnRefreshStart(object control)
        {
            try
            {
                var state = GetState(control);
                state.Refresh = Stopwatch.StartNew();
                var tree = GetTree(control);
                if (tree != null && state.Depth == 0) tree.BeginUpdate();
                state.Depth++;
            }
            catch { }
        }

        /// <summary>Ende des Refresh: Repaint-Sperre aufheben und Dauer protokollieren.</summary>
        public static void OnRefreshEnd(object control)
        {
            try
            {
                var state = GetState(control);
                if (state.Refresh != null) state.Refresh.Stop();
                state.Depth--;
                if (state.Depth < 0) state.Depth = 0;
                var tree = GetTree(control);
                if (tree != null && state.Depth == 0) tree.EndUpdate();
                Log("Refresh: Dauer=" + Millis(state.Refresh) + " ms " + DescribeNodes(control));
            }
            catch { }
        }

        private static State GetState(object control)
        {
            lock (_sync)
            {
                State state;
                if (!_states.TryGetValue(control, out state))
                {
                    state = new State();
                    _states[control] = state;
                }
                return state;
            }
        }

        private static long Millis(Stopwatch watch)
        {
            return watch == null ? 0 : watch.ElapsedMilliseconds;
        }

        /// <summary>Der TreeView des Control Rooms (ueber das TreeViewAndFilter-Feld).</summary>
        private static TreeView GetTree(object control)
        {
            foreach (var field in control.GetType().GetFields(BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public))
            {
                var value = field.GetValue(control);
                if (value == null) continue;
                var prop = value.GetType().GetProperty("Tree", BindingFlags.Instance | BindingFlags.Public);
                if (prop == null) continue;
                var tree = prop.GetValue(value, null) as TreeView;
                if (tree != null) return tree;
            }
            return null;
        }

        /// <summary>Knotenzahl - oder ein Hinweis, wenn der Control keinen Baum haelt.</summary>
        private static string DescribeNodes(object control)
        {
            var tree = GetTree(control);
            if (tree == null) return "kein Baum (rechte Seite)";
            return "Knoten=" + CountNodes(tree.Nodes);
        }

        private static int CountNodes(object control)
        {
            var tree = GetTree(control);
            if (tree == null) return 0;
            return CountNodes(tree.Nodes);
        }

        private static int CountNodes(TreeNodeCollection nodes)
        {
            int count = 0;
            foreach (TreeNode node in nodes)
            {
                count += 1 + CountNodes(node.Nodes);
            }
            return count;
        }

        private static void Log(string message)
        {
            Hooks.TraceMethodCall("ControlRoomPerf", message);
        }
    }
}