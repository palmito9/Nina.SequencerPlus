using NINA.Sequencer;
using NINA.Sequencer.Editing;
using System;
using System.Collections.Generic;

namespace NINA.Plugin.SequencerPlus {

    // A container an S+ entity always owns outside Items, Conditions and Triggers, declared to NINA's
    // edit history (NINA 1058+), as NINA's internal SequenceEditorChildList.Owned does for core entities.
    // The container itself never moves; NINA finds and edits its Items, Conditions and Triggers as usual.
    internal sealed class FixedEditorChildList : ISequenceEditorChildList {

        private readonly Func<ISequenceEntity> read;

        public FixedEditorChildList(string name, Func<ISequenceEntity> read) {
            Name = name;
            this.read = read;
        }

        public string Name { get; }

        public bool IsReadOnly => true;

        public IReadOnlyList<ISequenceEntity> Read() {
            ISequenceEntity child = read();
            return child == null ? System.Array.Empty<ISequenceEntity>() : new[] { child };
        }

        public void Insert(int index, ISequenceEntity entity) {
            throw new InvalidOperationException($"{Name} is a fixed editor child");
        }

        public void Remove(ISequenceEntity entity) {
            throw new InvalidOperationException($"{Name} is a fixed editor child");
        }

        public void Move(ISequenceEntity entity, int index) {
            throw new InvalidOperationException($"{Name} is a fixed editor child");
        }
    }
}
