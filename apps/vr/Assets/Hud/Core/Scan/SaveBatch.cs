using System;
using System.Collections.Generic;

namespace Hud.Core
{
    /// <summary>
    /// Changes already made in memory that are saved together: each has a way back if the save fails, and
    /// what may only happen once it has worked.
    /// </summary>
    public sealed class SaveBatch
    {
        readonly List<Action> undos = new List<Action>();
        readonly List<Action> saved = new List<Action>();

        public int Count { get { return undos.Count; } }

        /// <param name="undo">Takes the change back.</param>
        /// <param name="afterSave">Run once the change is on disk; may be null.</param>
        public void Add(Action undo, Action afterSave)
        {
            undos.Add(undo);
            saved.Add(afterSave);
        }

        /// <summary>
        /// Saves once, unless there is nothing to save. On failure every change is taken back, the newest
        /// first. The batch is empty afterwards.
        /// </summary>
        public bool Commit(Func<bool> save)
        {
            if (Count == 0) return true;
            bool ok = save();
            var back = undos.ToArray();
            var then = saved.ToArray();
            undos.Clear();
            saved.Clear();
            if (ok)
                foreach (Action action in then) action?.Invoke();
            else
                for (int i = back.Length - 1; i >= 0; i--) back[i]();
            return ok;
        }
    }
}
