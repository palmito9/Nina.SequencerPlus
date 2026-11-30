# -*- coding: utf-8 -*-
"""Sequencer+ v4 test-sequence log checker (Python 2.7 and Python 3).

Reads a NINA log (default: the newest *.log in %LOCALAPPDATA%\\NINA\\Logs that contains an
"SPTEST BEGIN" marker), collects the "SPTEST ..." markers written by the test sequences'
Annotation instructions and judges every test of every suite that ran, using
sptest_manifest.json (same folder as this script, or --manifest).

Per suite only the LAST run in the log is judged: from its last "SPTEST BEGIN <suite>" to the
first "SPTEST END <suite>" after it. Log health is judged only inside the judged runs: every ERROR,
swallowed exception and "Exception evaluating" flood between BEGIN and END counts; between the
"Loading sequence file" line that precedes the run (NINA logs it for a file opened with -s) and
BEGIN only sequence-loading problems count (converters, templates, the S+ upgrader). Everything
else in the log is listed but not counted. Reload a file before running it again: one-shot
triggers stay spent in a loaded file, and the <suite>-RELOAD test then fails.

Verdicts: PASS, FAIL, KNOWN (a FAIL that matches a documented known issue for this NINA build),
MISSING (no marker), OBS (observation, not judged), INVALID (a PASS that is meaningless while
another listed test fails), MANUAL. Test kinds: auto (PASS/FAIL markers), match (OBS lines
matched against regexes), log (NINA log lines matched against regexes), obs, manual.

Usage:
  python check_sptest_log.py [LOGFILE] [--manifest PATH] [--since TIME] [--suite ID]
                             [--all-errors] [--verbose]
  TIME: 'YYYY-MM-DDTHH:MM[:SS]', 'YYYY-MM-DD HH:MM[:SS]' or 'HH:MM[:SS]' (today).

Exit code: 0 = every judged test passed and the judged log is clean; 3 = only documented known
issues; 1 = new failures, missing tests or log problems; 2 = usage error (bad option, no log,
no manifest, unknown suite).
"""
from __future__ import print_function

import argparse
import codecs
import datetime
import io
import json
import os
import re
import sys

PY2 = sys.version_info[0] == 2
if PY2:
    if not sys.stdout.isatty() or (sys.stdout.encoding or '').lower() not in ('utf-8', 'utf8'):
        sys.stdout = codecs.getwriter('utf-8')(sys.stdout, 'replace')
    text_type = unicode  # noqa: F821
else:
    text_type = str
    try:
        sys.stdout.reconfigure(errors='replace')
    except Exception:
        pass

ENTRY_RE = re.compile(r'^(\d{4}-\d{2}-\d{2}T\d{2}:\d{2}:\d{2}\.\d+)\|([A-Z]+)\|(.*)$')
MARKER_RE = re.compile(r'^Annotation: SPTEST (BEGIN|DONE|END|PASS|FAIL|OBS|INFO|MANUAL|XERR) ?(.*)$')
VERSION_RE = re.compile(r'Version (\d+)\.(\d+)\.(\d+)\.(\d+)')
FLOOD_THRESHOLD = 20
LOAD_PROBLEMS = [
    (u'JsonCreationConverter.cs', re.compile(u'Deserialize failed')),
    (u'SequenceItemCreationConverter.cs', re.compile(u'Encountered unknown sequence item')),
    (u'SequenceContainerCreationConverter.cs', re.compile(u'Encountered unknown sequence container')),
    (u'SequenceConditionCreationConverter.cs', re.compile(u'Encountered unknown sequence condition')),
    (u'SequenceTriggerCreationConverter.cs', re.compile(u'Encountered unknown sequence trigger')),
    (u'TemplateController.cs', re.compile(u'Invalid template JSON')),
    (u'Sequence2VM.cs', re.compile(u'sequence file not found|failed to load', re.I)),
]
LOAD_SOURCE_RE = re.compile(u'(Converter|Sequence\\w*|Template\\w*|Upgrader|\\w*Function|Expression\\w*|Symbol\\w*)\\.cs$')


def u(s):
    if isinstance(s, text_type):
        return s
    try:
        return s.decode(sys.getfilesystemencoding() or 'mbcs')
    except Exception:
        return s.decode('utf-8', 'replace')


def out(s=u''):
    print(s)


def default_log_dir():
    base = os.environ.get('LOCALAPPDATA') or os.path.expanduser('~\\AppData\\Local')
    return os.path.join(u(base), u'NINA', u'Logs')


def logs_newest_first(log_dir):
    files = []
    for name in os.listdir(log_dir):
        if name.lower().endswith(u'.log'):
            p = os.path.join(log_dir, name)
            files.append((os.path.getmtime(p), p))
    files.sort(reverse=True)
    return [p for _, p in files]


def contains_begin(path):
    with io.open(path, 'r', encoding='utf-8', errors='replace') as f:
        for line in f:
            if u'|Annotation: SPTEST BEGIN ' in line:
                return True
    return False


def read_log(path):
    entries, cur, build = [], None, None
    with io.open(path, 'r', encoding='utf-8', errors='replace') as f:
        for n, raw in enumerate(f):
            line = raw.rstrip(u'\r\n')
            if build is None and n < 30:
                m = VERSION_RE.search(line)
                if m and line.startswith(u'-'):
                    build = int(m.group(4))
            m = ENTRY_RE.match(line)
            if m:
                if cur is not None:
                    entries.append(cur)
                parts = m.group(3).split(u'|', 3)
                if len(parts) == 4:
                    source, member, lineno, msg = parts
                elif len(parts) == 3:
                    source, member, lineno = parts
                    msg = u''
                else:
                    source, member, lineno, msg = u'', u'', u'', m.group(3)
                cur = {u'ts': m.group(1), u'level': m.group(2), u'source': source, u'member': member,
                       u'line': lineno, u'msg': msg, u'extra': []}
            elif cur is not None:
                cur[u'extra'].append(line)
    if cur is not None:
        entries.append(cur)
    for i, e in enumerate(entries):
        e[u'idx'] = i
    return entries, build


def parse_since(text):
    text = text.strip()
    for fmt in ('%Y-%m-%dT%H:%M:%S', '%Y-%m-%dT%H:%M', '%Y-%m-%d %H:%M:%S', '%Y-%m-%d %H:%M'):
        try:
            return datetime.datetime.strptime(text, fmt)
        except ValueError:
            pass
    for fmt in ('%H:%M:%S', '%H:%M'):
        try:
            t = datetime.datetime.strptime(text, fmt)
            today = datetime.date.today()
            return datetime.datetime(today.year, today.month, today.day, t.hour, t.minute, t.second)
        except ValueError:
            pass
    return None


def entry_time(e):
    return datetime.datetime.strptime(e[u'ts'][:19], '%Y-%m-%dT%H:%M:%S')


def markers_of(entries):
    res = []
    for e in entries:
        if e[u'source'] != u'Annotation.cs':
            continue
        m = MARKER_RE.match(e[u'msg'])
        if not m:
            continue
        kind, rest = m.group(1), m.group(2).strip()
        if kind == u'XERR':
            p = rest.split(u' ', 2)
            res.append({u'kind': kind, u'phase': p[0] if p else u'', u'id': p[1] if len(p) > 1 else u'', u'detail': u'', u'e': e})
        else:
            p = rest.split(u' ', 1)
            res.append({u'kind': kind, u'id': p[0] if p else u'', u'detail': p[1] if len(p) > 1 else u'', u'e': e})
    return res


def is_exceptionish(e):
    if u'Exception' in e[u'msg'] or u'Exception' in u' '.join(e[u'extra'][:1]):
        return True
    return any(x.startswith(u'   at ') for x in e[u'extra'][:3])


def known_applies(known, build, detail):
    if not known:
        return False
    if isinstance(known, dict):
        lo, hi = known.get(u'minBuild'), known.get(u'maxBuild')
        if build is not None:
            if lo is not None and build < lo:
                return False
            if hi is not None and build > hi:
                return False
        rx = known.get(u'detailRegex')
        if rx and not re.search(rx, detail or u''):
            return False
    return True


def known_text(known):
    if isinstance(known, dict):
        return known.get(u'text', u'')
    return known


def main(argv):
    ap = argparse.ArgumentParser(add_help=True, description='Sequencer+ v4 SPTEST log checker')
    ap.add_argument('log', nargs='?')
    ap.add_argument('--manifest')
    ap.add_argument('--since')
    ap.add_argument('--suite')
    ap.add_argument('--all-errors', action='store_true')
    ap.add_argument('--verbose', action='store_true')
    try:
        a = ap.parse_args(argv[1:])
    except SystemExit:
        return 2

    here = os.path.dirname(os.path.abspath(u(argv[0])))
    manifest_path = u(a.manifest) if a.manifest else os.path.join(here, u'sptest_manifest.json')
    if not os.path.isfile(manifest_path):
        out(u'ERROR: manifest not found: %s (it must sit next to this script or be given with --manifest)' % manifest_path)
        return 2
    with io.open(manifest_path, 'r', encoding='utf-8') as f:
        manifest = json.loads(f.read())
    suites = [s for s in manifest.get(u'suites', []) if s.get(u'runnable', True)]
    all_cases = {}
    for s in manifest.get(u'suites', []):
        for c in s.get(u'cases', []):
            all_cases[c[u'id']] = (s[u'id'], c)
    if a.suite:
        sel = [s for s in suites if s[u'id'].upper() == u(a.suite).upper()]
        if not sel:
            out(u'ERROR: --suite %s is not a runnable suite id (%s)' % (u(a.suite), u', '.join(s[u'id'] for s in suites)))
            return 2
        suites = sel

    if a.log:
        log_path = u(a.log)
        if not os.path.isfile(log_path):
            out(u'ERROR: log file not found: %s' % log_path)
            return 2
    else:
        d = default_log_dir()
        if not os.path.isdir(d):
            out(u'ERROR: no NINA log folder at %s' % d)
            return 2
        cands = logs_newest_first(d)
        log_path = next((p for p in cands if contains_begin(p)), None)
        if log_path is None:
            out(u'ERROR: no log in %s contains an SPTEST BEGIN marker' % d)
            return 2

    entries, build = read_log(log_path)
    if a.since:
        cut = parse_since(u(a.since))
        if cut is None:
            out(u'ERROR: --since must be YYYY-MM-DDTHH:MM[:SS], YYYY-MM-DD HH:MM[:SS] or HH:MM[:SS]')
            return 2
        entries = [e for e in entries if entry_time(e) >= cut]
        for i, e in enumerate(entries):
            e[u'idx'] = i
    marks = markers_of(entries)
    known_log_errors = manifest.get(u'knownLogErrors', [])

    out(u'Log      : %s' % log_path)
    out(u'NINA     : %s' % (u'3.3.0.%d' % build if build else u'unknown build (header not found)'))
    out(u'Manifest : %s' % manifest_path)
    if a.since:
        out(u'Since    : %s' % u(a.since))
    out(u'Entries  : %d' % len(entries))
    out(u'')

    bad = False
    known_only = True
    totals = dict(PASS=0, FAIL=0, KNOWN=0, MISSING=0, OBS=0, INVALID=0, MANUAL=0)
    run_ranges = []
    load_ranges = []
    ran_any = False
    excused = set()

    spans = {}
    for s in suites:
        bs = [m for m in marks if m[u'kind'] == u'BEGIN' and m[u'id'] == s[u'id']]
        if bs:
            st = bs[-1][u'e'][u'idx']
            en = [m for m in marks if m[u'kind'] == u'END' and m[u'id'] == s[u'id'] and m[u'e'][u'idx'] > st]
            spans[s[u'id']] = (st, en[0][u'e'][u'idx'] if en else len(entries) - 1)
    load_lines = [e[u'idx'] for e in entries if e[u'source'] == u'Sequence2VM.cs' and u'Loading sequence file' in e[u'msg']]

    for s in suites:
        sid = s[u'id']
        begins = [m for m in marks if m[u'kind'] == u'BEGIN' and m[u'id'] == sid]
        if not begins:
            out(u'=== %s - %s : NOT RUN' % (sid, s.get(u'title', u'')))
            continue
        ran_any = True
        b = begins[-1]
        start = b[u'e'][u'idx']
        ends = [m for m in marks if m[u'kind'] == u'END' and m[u'id'] == sid and m[u'e'][u'idx'] > start]
        stop = ends[0][u'e'][u'idx'] if ends else len(entries) - 1
        prev_stop = max([sp[1] for k, sp in spans.items() if k != sid and sp[1] < start] or [-1])
        load = [i for i in load_lines if prev_stop < i < start]
        run_ranges.append((start, stop))
        if load:
            load_ranges.append((load[-1], start - 1))
        run = [m for m in marks if start <= m[u'e'][u'idx'] <= stop]
        case_ids = set(c[u'id'] for c in s.get(u'cases', []))
        after = [m for m in marks if m[u'e'][u'idx'] > stop and m[u'id'] in case_ids and m[u'kind'] in (u'PASS', u'FAIL', u'OBS')]
        done = any(m[u'kind'] == u'DONE' and m[u'id'] == sid for m in run)
        status = u'run %d of %d at %s' % (len(begins), len(begins), b[u'e'][u'ts'])
        if s.get(u'expectDone', True):
            status += u', DONE' if done else u', NO DONE MARKER (stopped early?)'
            if not done:
                bad = True
                known_only = False
        else:
            if done:
                status += u', DONE LOGGED ALTHOUGH IT MUST BE SKIPPED'
                bad = True
                known_only = False
            else:
                status += u', no DONE (expected)'
        status += u', END' if ends else u', NO END MARKER'
        if not ends:
            bad = True
            known_only = False
        out(u'=== %s - %s : %s' % (sid, s.get(u'title', u''), status))

        # XERR windows inside the run
        xwin = {}
        for m in run:
            if m[u'kind'] != u'XERR':
                continue
            if m[u'phase'] == u'BEGIN':
                xwin.setdefault(m[u'id'], []).append([m[u'e'][u'idx'], None])
            elif m[u'phase'] == u'END' and xwin.get(m[u'id']) and xwin[m[u'id']][-1][1] is None:
                xwin[m[u'id']][-1][1] = m[u'e'][u'idx']
        case_xerr_fail = {}
        for cid, wins in xwin.items():
            case = all_cases.get(cid, (None, {}))[1]
            allow = [re.compile(r) for r in case.get(u'xerrAllow', [])]
            require = case.get(u'xerrRequire', [])
            seen_req = dict((r, False) for r in require)
            for w in wins:
                lo, hi = w[0], (w[1] if w[1] is not None else stop)
                if w[1] is None:
                    case_xerr_fail.setdefault(cid, []).append(u'XERR window not closed (run aborted inside it?)')
                for e in entries[lo:hi + 1]:
                    text = e[u'msg'] + u' ' + u' '.join(e[u'extra'][:2])
                    for r in require:
                        if re.search(r, text):
                            seen_req[r] = True
                    if e[u'level'] in (u'ERROR', u'WARNING') and (not allow or any(r.search(text) for r in allow)):
                        excused.add(e[u'idx'])
                    elif e[u'level'] in (u'INFO', u'DEBUG') and is_exceptionish(e) and (not allow or any(r.search(text) for r in allow)):
                        excused.add(e[u'idx'])
            for r, ok in seen_req.items():
                if not ok:
                    case_xerr_fail.setdefault(cid, []).append(u'expected log entry /%s/ not found' % r)

        verdicts = {}
        lines = []
        for c in s.get(u'cases', []):
            cid = c[u'id']
            kind = c.get(u'kind', u'auto')
            title = c.get(u'title', u'')
            fails = [m[u'detail'] for m in run if m[u'id'] == cid and m[u'kind'] == u'FAIL']
            passes = [m for m in run if m[u'id'] == cid and m[u'kind'] == u'PASS']
            obs = [m[u'detail'] for m in run if m[u'id'] == cid and m[u'kind'] == u'OBS']
            for x in case_xerr_fail.get(cid, []):
                fails.append(x)
            for rx in c.get(u'expectLog', []):
                lo = start
                if not any(re.search(rx, e[u'msg']) for e in entries[lo:stop + 1]):
                    fails.append(u'expected log line /%s/ not found' % rx)
            if fails:
                v, detail = u'FAIL', u' | '.join(fails)
            elif kind == u'manual':
                v, detail = u'MANUAL', u' | '.join(obs) or u'manual check, see README'
            elif kind == u'log':
                v, detail = u'PASS', u'expected log line(s) found'
            elif kind == u'obs':
                v, detail = (u'OBS', u' | '.join(obs)) if (obs or passes) else (u'MISSING', u'no OBS marker')
            elif kind == u'match':
                pats = c.get(u'expectObs', [])
                if not obs:
                    v, detail = u'MISSING', u'no OBS marker'
                elif len(obs) != len(pats):
                    v, detail = u'FAIL', u'expected %d OBS lines, got %d: %s' % (len(pats), len(obs), u' | '.join(obs))
                else:
                    bad_m = [(p, o) for p, o in zip(pats, obs) if not re.search(p, o)]
                    if bad_m:
                        v, detail = u'FAIL', u'; '.join(u'"%s" does not match /%s/' % (o, p) for p, o in bad_m)
                    else:
                        v, detail = u'PASS', u' | '.join(obs)
            elif len(passes) >= int(c.get(u'passes', 1)):
                v, detail = u'PASS', u' | '.join(obs)
            else:
                v, detail = u'MISSING', u'PASS markers %d of %d' % (len(passes), int(c.get(u'passes', 1)))
            if v == u'FAIL' and known_applies(c.get(u'knownIssue'), build, detail):
                v = u'KNOWN'
                detail += u'  [known issue: %s]' % known_text(c.get(u'knownIssue'))
            verdicts[cid] = v
            lines.append((cid, title, v, detail, c))
        for cid, title, v, detail, c in lines:
            if v == u'PASS':
                inval = [x for x in c.get(u'invalidatedBy', []) if verdicts.get(x) in (u'FAIL', u'KNOWN', u'MISSING')]
                if inval:
                    v = u'INVALID'
                    detail = (detail + u'  ' if detail else u'') + u'[not meaningful while %s fails]' % u', '.join(inval)
            totals[v] += 1
            if v in (u'FAIL', u'MISSING'):
                bad = True
                known_only = False
            if v == u'KNOWN':
                bad = True
            if v != u'PASS' or a.verbose or detail:
                out(u'  %-8s %-9s %s%s' % (v, cid, title, (u' | ' + detail) if detail else u''))
        canaries = [c[u'id'] for c in s.get(u'cases', []) if c.get(u'canary')]
        if canaries and any(verdicts.get(x) != u'PASS' for x in canaries):
            out(u'  !! UNTRUSTED: the If/Then/Else canary of this suite did not pass, so its other verdicts cannot be trusted')
            bad = True
            known_only = False
        if after:
            out(u'  !! %d markers of this suite after its END (partial re-run without BEGIN?) were not judged' % len(after))
            bad = True
            known_only = False
        out(u'')

    if not ran_any:
        out(u'NO SUITE RAN in this log (no SPTEST BEGIN marker). Wrong log, log level above INFO, or --since too late?')
        bad = True
        known_only = False
    stray = sorted(set(m[u'id'] for m in marks if m[u'kind'] in (u'PASS', u'FAIL', u'OBS') and m[u'id'] not in all_cases))
    if stray:
        out(u'Markers with IDs that are not in the manifest (stale manifest?): %s' % u', '.join(stray))
        bad = True
        known_only = False
    manual = [m for m in marks if m[u'kind'] == u'MANUAL']
    if manual:
        out(u'Manual-check reminders logged:')
        for m in manual:
            out(u'  %s %s %s' % (m[u'e'][u'ts'], m[u'id'], m[u'detail']))
        out(u'')

    def in_run(e):
        return any(lo <= e[u'idx'] <= hi for lo, hi in run_ranges)

    def in_load(e):
        return any(lo <= e[u'idx'] <= hi for lo, hi in load_ranges)

    def judged(e):
        return in_run(e) or (in_load(e) and LOAD_SOURCE_RE.search(e[u'source'] or u'') is not None)

    def known_log(e):
        text = e[u'source'] + u'|' + e[u'member'] + u'|' + e[u'msg'] + u' ' + u' '.join(e[u'extra'][:2])
        for k in known_log_errors:
            if re.search(k[u'regex'], text):
                return k
        return None

    loadp_all = [e for e in entries if (in_run(e) or in_load(e)) and any(e[u'source'] == src and rx.search(e[u'msg']) for src, rx in LOAD_PROBLEMS)]
    loadp_idx = set(e[u'idx'] for e in loadp_all)
    loadp = [e for e in loadp_all if not known_log(e)]
    errs = [e for e in entries if judged(e) and e[u'level'] == u'ERROR' and e[u'idx'] not in excused and e[u'idx'] not in loadp_idx]
    known_errs = [e for e in errs if known_log(e)] + [e for e in loadp_all if known_log(e)]
    errs = [e for e in errs if not known_log(e)]
    swallowed = [e for e in entries if judged(e) and e[u'level'] in (u'INFO', u'WARNING', u'DEBUG') and e[u'idx'] not in excused
                 and is_exceptionish(e) and e[u'source'] != u'Annotation.cs' and not known_log(e)]
    evals = [e for e in entries if judged(e) and u'Exception evaluating' in e[u'msg']]
    outside = [e for e in entries if not judged(e) and e[u'level'] == u'ERROR' and e[u'idx'] not in loadp_idx]

    out(u'--- Log health (inside the judged runs) ---')
    out(u'Unexpected ERRORs: %d   known log errors: %d   excused (XERR) entries: %d   swallowed exceptions: %d   ERRORs outside judged runs (not counted): %d'
        % (len(errs), len(known_errs), len(excused), len(swallowed), len(outside)))
    if known_errs:
        out(u'Known log errors (documented, not counted as failures):')
        for e in sorted(known_errs, key=lambda x: x[u'idx'])[:12]:
            out(u'  %s %s|%s|%s  -> %s' % (e[u'ts'], e[u'source'], e[u'member'], e[u'line'], known_log(e).get(u'note', u'')))
    if evals:
        flood = {}
        for e in evals:
            k = re.sub(r'\d+', u'#', e[u'msg'])[:160]
            flood[k] = flood.get(k, 0) + 1
        out(u'"Exception evaluating" entries: %d' % len(evals))
        for k, v in sorted(flood.items(), key=lambda kv: -kv[1])[:10]:
            out(u'  %5d x %s%s' % (v, k, u'   <-- FLOOD' if v >= FLOOD_THRESHOLD else u''))
        if len(evals) >= FLOOD_THRESHOLD:
            bad = True
            known_only = False
    if loadp:
        bad = True
        known_only = False
        out(u'Load problems: %d' % len(loadp))
        for e in loadp[:20]:
            out(u'  %s %s %s' % (e[u'ts'], e[u'source'], e[u'msg'][:300]))
    if swallowed:
        bad = True
        known_only = False
        out(u'Exceptions logged below ERROR:')
        for e in swallowed[:15]:
            out(u'  %s %-7s %s|%s %s' % (e[u'ts'], e[u'level'], e[u'source'], e[u'member'], e[u'msg'][:250]))
    shown = errs if a.all_errors else errs[:25]
    if shown:
        bad = True
        known_only = False
        out(u'Unexpected ERRORs%s:' % (u'' if a.all_errors else u' (first 25; --all-errors for all)'))
        for e in shown:
            out(u'  %s %s|%s %s' % (e[u'ts'], e[u'source'], e[u'member'], e[u'msg'][:300]))
            for x in e[u'extra'][:2]:
                out(u'      %s' % x[:300])
    if a.verbose and excused:
        out(u'Excused entries (inside XERR windows):')
        for e in entries:
            if e[u'idx'] in excused:
                out(u'  %s %-7s %s|%s %s' % (e[u'ts'], e[u'level'], e[u'source'], e[u'member'], e[u'msg'][:200]))
    out(u'')
    out(u'TOTAL: %d pass, %d fail, %d known issue, %d missing, %d invalid, %d observations, %d manual'
        % (totals[u'PASS'], totals[u'FAIL'], totals[u'KNOWN'], totals[u'MISSING'], totals[u'INVALID'], totals[u'OBS'], totals[u'MANUAL']))
    if not bad:
        out(u'RESULT: ALL JUDGED TESTS PASSED, LOG CLEAN')
        return 0
    if known_only:
        out(u'RESULT: ONLY DOCUMENTED KNOWN ISSUES')
        return 3
    out(u'RESULT: FAILURES OR PROBLEMS FOUND')
    return 1


if __name__ == '__main__':
    sys.exit(main(sys.argv))
