#region "copyright"

/*
    Copyright © 2016 - 2023 Stefan Berg <isbeorn86+NINA@googlemail.com> and the N.I.N.A. contributors

    This file is part of N.I.N.A. - Nighttime Imaging 'N' Astronomy.

    This Source Code Form is subject to the terms of the Mozilla Public
    License, v. 2.0. If a copy of the MPL was not distributed with this
    file, You can obtain one at http://mozilla.org/MPL/2.0/.
*/

#endregion "copyright"

using Newtonsoft.Json;
using NINA.Core.Model;
using NINA.Sequencer.Validations;
using NINA.Equipment.Interfaces.Mediator;
using System;
using System.Collections.Generic;
using System.ComponentModel.Composition;
using System.Runtime.Serialization;
using System.Threading;
using System.Threading.Tasks;
using NINA.Core.Model.Equipment;
using NINA.Sequencer.SequenceItem;

namespace NINA.Plugin.SequencerPlus {

    // ─────────────────────────────────────────────────────────────────────
    // DEPRECATED in v4 — NINA 3.3 natively provides expression-backed
    // filter selection on its own SwitchFilter ([IsExpression] int Xfilter).
    // The v4 sequence upgrader (Stage 8) redirects old SwitchFilter JSON
    // to NINA.Sequencer.SequenceItem.FilterWheel.SwitchFilter.
    // This shell class is retained only so old JSON can still deserialize
    // before the upgrader runs.  [Export] removed — not visible in v4 UI.
    // ─────────────────────────────────────────────────────────────────────
    [ExportMetadata("Name", "Switch Filter + (deprecated)")]
    [ExportMetadata("Description", "Use NINA's native Switch Filter in v4")]
    [ExportMetadata("Icon", "FW_NoFill_SVG")]
    [ExportMetadata("Category", "Sequencer+ (Enhanced Instructions)")]
    [JsonObject(MemberSerialization.OptIn)]
    public class SwitchFilter : SequenceItem, IValidatable {

        [ImportingConstructor]
        public SwitchFilter() : base() {
        }

        private SwitchFilter(SwitchFilter cloneMe) : this() {
            CopyMetaData(cloneMe);
            Filter      = cloneMe.Filter;
            FilterExpr  = cloneMe.FilterExpr;
            FInfo       = cloneMe.FInfo;
        }

        public override object Clone() => new SwitchFilter(this);

        [JsonProperty]
        public string FilterExpr { get; set; } = "(Current)";

        // Kept for sequence-file round-tripping; not used in v4.
        [JsonProperty]
        public FilterInfo FInfo { get; set; } = new FilterInfo();

        // Kept for sequence-file round-tripping; not used in v4.
        [JsonProperty]
        public int Filter { get; set; } = -1;

        public IList<string> Issues { get; set; } = new List<string>();

        public bool Validate() {
            Issues = new List<string>();
            return true;
        }

        public override Task Execute(IProgress<ApplicationStatus> progress, CancellationToken token) {
            throw new SequenceItemSkippedException(
                "v3 SwitchFilter is deprecated — use NINA's native Switch Filter (v4 upgrader replaces this automatically)");
        }

        public override string ToString() {
            return $"Category: {Category}, Item: {nameof(SwitchFilter)} [deprecated], FilterExpr: {FilterExpr}";
        }
    }
}
