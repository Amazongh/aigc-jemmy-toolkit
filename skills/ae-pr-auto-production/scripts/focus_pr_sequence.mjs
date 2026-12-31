/**
 * 强制让 Adobe Premiere Pro 2025 的「时间线」与「节目」监视器（Program Monitor）
 * 可见并锁定到当前正在工作的序列（彻底杜绝出现“节目: (无序列)”）。
 *
 * 用法：
 *   D:\codex\node\node.exe C:\Users\Amazon\.gemini\config\skills\ae-pr-auto-production\scripts\focus_pr_sequence.mjs
 *   D:\codex\node\node.exe C:\Users\Amazon\.gemini\config\skills\ae-pr-auto-production\scripts\focus_pr_sequence.mjs --sequence "MySeq" --time 10.5 --show
 */
import { execFileSync } from "node:child_process";
import { buildToolScript, escapeForExtendScript } from "file:///D:/gemini/tools/premiere-pro-mcp/node_modules/premiere-pro-mcp/dist/bridge/script-builder.js";
import { sendCommand } from "file:///D:/gemini/tools/premiere-pro-mcp/node_modules/premiere-pro-mcp/dist/bridge/file-bridge.js";

const argv = process.argv.slice(2);
let sequenceArg = null;
let timeArg = null;
let showWindow = false;

for (let i = 0; i < argv.length; i++) {
  if ((argv[i] === "--sequence" || argv[i] === "-s") && argv[i + 1]) {
    sequenceArg = argv[++i];
  } else if ((argv[i] === "--time" || argv[i] === "-t") && argv[i + 1] !== undefined) {
    const parsed = Number(argv[++i]);
    if (Number.isFinite(parsed) && parsed >= 0) timeArg = parsed;
  } else if (argv[i] === "--show") {
    showWindow = true;
  }
}

const tempDir = process.env.PREMIERE_TEMP_DIR || "C:\\Users\\Amazon\\AppData\\Local\\premiere-mcp-bridge";
const seqLookup = sequenceArg
  ? `var seq = __findSequence("${escapeForExtendScript(sequenceArg)}"); if (!seq) return __refuse("Sequence not found: ${escapeForExtendScript(sequenceArg)}");`
  : `var seq = app.project ? (app.project.activeSequence || (app.project.sequences.numSequences > 0 ? app.project.sequences[0] : null)) : null; if (!seq) return __refuse("No sequence available in the active project");`;

const timeMove = timeArg !== null
  ? `
    var reqTicks = __secondsToTicks(${timeArg});
    var endTicks = parseFloat(seq.end);
    var snappedTicks = __snapSequenceTicks(seq, reqTicks);
    var clampedTicks = (isFinite(endTicks) && endTicks >= 0) ? Math.min(snappedTicks, __snapSequenceTicks(seq, endTicks)) : snappedTicks;
    var digits = __tickDigits(clampedTicks);
    if (digits) try { seq.setPlayerPosition(digits); } catch (ePos) {}
  `
  : `
    // 原位刷新一次播放头，确保「节目」监视器立即重绘当前帧
    try {
      var curTicks = seq.getPlayerPosition().ticks;
      if (curTicks !== undefined && curTicks !== null) seq.setPlayerPosition(String(curTicks));
    } catch (eRefresh) {}
  `;

const script = buildToolScript(`
  if (!app.project) return __refuse("No project is open in Premiere Pro");
  ${seqLookup}
  var vis = __ensureSequenceVisibleInMonitor(seq, app.project);
  ${timeMove}
  var posSeconds = null;
  try { posSeconds = __ticksToSeconds(seq.getPlayerPosition().ticks); } catch (eReadPos) {}
  return __result({
    project: app.project.name,
    projectPath: app.project.path,
    sequence: seq.name,
    sequenceId: String(seq.sequenceID),
    opened: !!vis.opened,
    madeCurrent: !!vis.madeCurrent,
    playheadSeconds: posSeconds
  });
`);

const res = await sendCommand(script, { tempDir });
if (showWindow) {
  try {
    execFileSync("powershell", [
      "-NoProfile", "-ExecutionPolicy", "Bypass",
      "-File", "C:\\Users\\Amazon\\.gemini\\config\\skills\\ae-pr-auto-production\\scripts\\show_live_window.ps1",
      "-App", "PR",
    ], { stdio: "ignore" });
  } catch {}
}
console.log(JSON.stringify(res, null, 2));
if (!res?.success) process.exit(1);
