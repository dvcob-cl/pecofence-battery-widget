# <pecofence.type>streamable</pecofence.type>
# PecoFence 外设电量实时监控脚本围栏（对接本地 PecoBatteryDaemon 127.0.0.1:19215）
# 无需额外测试实例，可直接通过 PecoFence「用自己的脚本」挂载到当前主桌面实时运行。

import json
import os
import subprocess
import sys
import threading
import time
import urllib.parse
import urllib.request
from datetime import datetime

if hasattr(sys.stdout, "reconfigure"):
    sys.stdout.reconfigure(encoding="utf-8", line_buffering=True)

BASE_URL = "http://127.0.0.1:19215"
POLL_SECONDS = 5
NO_PROXY_OPENER = urllib.request.build_opener(urllib.request.ProxyHandler({}))

KIND_ICONS = {
    "mouse": "🖱️",
    "keyboard": "⌨️",
    "headset": "🎧",
    "controller": "🎮",
    "host": "💻",
    "other": "🔋",
}

state_lock = threading.Lock()
wake_event = threading.Event()
show_asleep = False
selected_id = None
force_refresh_flag = False
last_rendered = None
last_autostart_attempt = 0.0


def http_json(method, path):
    req = urllib.request.Request(BASE_URL + path, method=method)
    if method == "POST":
        req.data = b"{}"
        req.add_header("Content-Type", "application/json")
    with NO_PROXY_OPENER.open(req, timeout=3.0) as resp:
        raw = resp.read().decode("utf-8", errors="replace")
        return json.loads(raw) if raw else {}


def battery_bar(percent, width=10):
    if percent is None:
        return "░" * width
    p = max(0, min(100, int(percent)))
    filled = round((p / 100.0) * width)
    return "█" * filled + "░" * (width - filled)


def status_color(dev):
    st = dev.get("status")
    conn = dev.get("connectionState")
    if st in ("asleep", "offline"):
        return "gray"
    if st == "unsupported":
        return "yellow" if conn == "active" else "gray"
    if st == "charging" or dev.get("charging"):
        return "blue"
    cap = dev.get("capacity")
    if cap is None:
        return "gray"
    if cap <= 20:
        return "red"
    if cap <= 49:
        return "orange"
    return "green"


def format_eta(minutes):
    if not isinstance(minutes, (int, float)) or minutes <= 0:
        return "采样积累中"
    minutes = int(minutes)
    h, m = divmod(minutes, 60)
    if h > 0:
        return f"{h}小时{m}分" if m else f"{h}小时"
    return f"{m}分钟"


def format_age(sec):
    if not isinstance(sec, (int, float)) or sec < 5:
        return "刚刚"
    sec = int(sec)
    if sec < 60:
        return f"{sec}秒前"
    if sec < 3600:
        return f"{sec // 60}分钟前"
    return f"{sec // 3600}小时前"


def safe_tip(text):
    return text.replace("|", "/").replace('"', "'").replace("\n", " ")


def build_lines(data, detail_id, include_asleep):
    lines = []
    devices = data.get("devices") or []
    host_bat = data.get("hostBattery")

    if detail_id:
        target = next((d for d in devices if d.get("id") == detail_id), None)
        if not target:
            return build_lines(data, None, include_asleep)

        icon = KIND_ICONS.get(target.get("kind"), "🔋")
        cap = target.get("capacity")
        cap_str = f"{cap}%" if isinstance(cap, int) else "--"
        lines.append(f"← 返回设备列表 | action=back icon=↩️ color=blue")
        lines.append("---")
        lines.append(f"{target.get('name')} ({cap_str}) | icon={icon} color={status_color(target)}")

        st_map = {
            "online": "在线",
            "charging": "充电中 ⚡",
            "asleep": "休眠或已关机",
            "unsupported": "已接入(活跃) · 2.4G不报电量" if target.get("connectionState") == "active" else "仅接收器 · 未活跃/未开放电量",
            "offline": "已断开",
        }
        st_label = st_map.get(target.get("status"), target.get("status") or "")
        lines.append(f"状态: {st_label}  ·  通道: {(target.get('transport') or '').upper()} ({target.get('driver')}) | color=gray")
        if target.get("status") == "unsupported":
            last_act = target.get("lastActivityAt")
            if last_act:
                act_age = max(0, int(time.time() - last_act / 1000.0))
                lines.append(f"输入活跃检测: 最近输入于 {format_age(act_age)}（已确认接入且正在使用） | icon=⌨️ color=yellow")
            else:
                lines.append("输入活跃检测: 暂未捕获到按键或移动（可能仅插着接收器或未开机） | icon=💤 color=gray")
            diag = target.get("diagnostic") or target.get("note") or "该设备 2.4G 接收器未开放主机电量查询，可尝试切换蓝牙模式或查看机身指示灯"
            lines.append(f"硬件说明: {safe_tip(diag)} | icon=💡 color=yellow")
            try:
                scan_st = http_json("GET", "/api/scan/status")
                if scan_st.get("active"):
                    rem = scan_st.get("remainingSec", 0)
                    cands = len(scan_st.get("candidates") or [])
                    lines.append(f"30s 扫描进行中: 剩余 {rem} 秒 · 已捕获 {cands} 个候选字段 | icon=🔍 color=blue")
            except Exception:
                pass
        else:
            lines.append(f"电量条: {battery_bar(cap, 14)} {cap_str} | color={status_color(target)}")

        try:
            hist = http_json("GET", f"/api/devices/{urllib.parse.quote(detail_id, safe='')}/history?range=24h")
        except Exception:
            hist = {}

        pts = hist.get("points") or []
        drain = hist.get("drainPerHour") or target.get("drainRatePerHour")
        eta = hist.get("etaMinutes") or target.get("estimatedMinutesLeft")
        last_chg = hist.get("lastChargedAt") or target.get("lastChargedAt")

        drain_str = f"{drain}% / 小时" if isinstance(drain, (int, float)) else "采样积累中"
        last_chg_str = datetime.fromtimestamp(last_chg / 1000.0).strftime("%m-%d %H:%M") if last_chg else "暂无记录"

        lines.append(f"耗电速率: {drain_str} | icon=📉")
        lines.append(f"预计续航: {format_eta(eta)} | icon=⏳")
        lines.append(f"上次充满: {last_chg_str} | icon=⚡")
        lines.append(f"24h 采样点: {len(pts)} 个  ·  读数: {format_age(target.get('readingAgeSec'))} | color=gray")
        lines.append("---")
        if target.get("status") == "unsupported":
            lines.append("开始 30 秒扫描探测 | action=scan icon=🔍 color=blue")
        lines.append("立即重扫硬件 | action=refresh icon=🔄 color=blue")
        return lines

    online_count = sum(1 for d in devices if d.get("status") in ("online", "charging"))
    active_nobat_count = sum(1 for d in devices if d.get("status") == "unsupported" and d.get("connectionState") == "active")
    asleep_count = sum(1 for d in devices if d.get("status") in ("asleep", "offline") or (d.get("status") == "unsupported" and d.get("connectionState") != "active"))
    now_str = datetime.now().strftime("%H:%M:%S")
    head_parts = [f"在线 {online_count} 台"]
    if active_nobat_count > 0:
        head_parts.append(f"已接入(无电量) {active_nobat_count} 台")
    head_parts.append(f"共 {len(devices)} 台 ({now_str})")
    lines.append(f"{' · '.join(head_parts)} | icon=🔋 color=blue")
    lines.append("---")

    visible = [
        d for d in devices
        if include_asleep
        or d.get("status") in ("online", "charging")
        or (d.get("status") == "unsupported" and d.get("connectionState") == "active")
    ]
    if not visible:
        lines.append("当前暂无在线外设（可展开休眠设备或点击刷新） | color=gray")

    for d in visible:
        icon = KIND_ICONS.get(d.get("kind"), "🔋")
        name = d.get("name") or d.get("id")
        st = d.get("status")
        conn = d.get("connectionState")
        cap = d.get("capacity")
        color = status_color(d)
        did = d.get("id")

        if st == "charging" or d.get("charging"):
            val_txt = f"⚡ {cap}%" if isinstance(cap, int) else "⚡ 充电中"
            bar = battery_bar(cap, 8)
            row = f"{name}  {bar}  {val_txt}"
        elif st == "online" and isinstance(cap, int):
            bar = battery_bar(cap, 8)
            row = f"{name}  {bar}  {cap}%"
        elif st == "unsupported":
            row = f"{name}  已接入(活跃) · 2.4G不报电量" if conn == "active" else f"{name}  仅接收器 · 未活跃"
        else:
            last_str = f" (上次 {cap}%)" if isinstance(cap, int) else ""
            row = f"{name}  休眠/关机{last_str}"

        diag_hint = d.get("diagnostic") or d.get("note") or ""
        tip = safe_tip(
            f"点击查看详情 | 厂商: {d.get('vendor') or '-'} | 驱动: {d.get('driver')} | {diag_hint or ('更新: ' + format_age(d.get('readingAgeSec')))}"
        )
        lines.append(f'{row} | icon={icon} color={color} action=detail:{did} tooltip="{tip}"')

    if isinstance(host_bat, dict) and isinstance(host_bat.get("capacity"), int):
        hcap = host_bat["capacity"]
        hchg = "⚡" if host_bat.get("charging") else ""
        lines.append(f"本机电池  {battery_bar(hcap, 8)}  {hchg}{hcap}% | icon=💻 color={status_color(host_bat)}")

    lines.append("---")
    toggle_txt = f"隐藏休眠设备 ({asleep_count})" if include_asleep else f"显示休眠设备 ({asleep_count})"
    if asleep_count > 0:
        lines.append(f"{toggle_txt} | action=toggle_asleep icon=👁️ color=gray")
    lines.append("立即刷新电量 | action=refresh icon=🔄 color=blue")
    return lines


def stdin_listener():
    global show_asleep, selected_id, force_refresh_flag
    for raw in sys.stdin:
        act = raw.strip()
        if not act:
            continue
        with state_lock:
            if act == "refresh":
                force_refresh_flag = True
            elif act == "scan":
                try:
                    http_json("POST", "/api/scan/start")
                except Exception:
                    pass
            elif act == "toggle_asleep":
                show_asleep = not show_asleep
            elif act == "back":
                selected_id = None
            elif act.startswith("detail:"):
                selected_id = act[len("detail:"):]
        wake_event.set()


def emit_screen(lines):
    global last_rendered
    payload = "\n".join(lines)
    if payload == last_rendered:
        return
    last_rendered = payload
    sys.stdout.write("~~~\n")
    sys.stdout.write(payload + "\n")
    sys.stdout.flush()


def try_autostart_daemon():
    global last_autostart_attempt
    now = time.time()
    if now - last_autostart_attempt < 30.0:
        return False
    last_autostart_attempt = now

    script_dir = os.path.dirname(os.path.abspath(__file__))
    repo_root = os.path.dirname(script_dir)
    candidates = [
        os.path.join(os.environ.get("LOCALAPPDATA", ""), "PecoBatteryDaemon", "PecoBatteryDaemonNative.exe"),
        os.path.join(repo_root, "daemon-native", "build", "PecoBatteryDaemonNative.exe"),
    ]
    exe_path = next((p for p in candidates if p and os.path.isfile(p)), None)
    if not exe_path:
        return False

    flags = getattr(subprocess, "CREATE_NO_WINDOW", 0x08000000) | getattr(subprocess, "DETACHED_PROCESS", 0x00000008)
    try:
        subprocess.Popen([exe_path, "--port", "19215", "--interval", "15"],
                         creationflags=flags, close_fds=True)
    except Exception:
        return False

    for _ in range(12):
        time.sleep(0.25)
        try:
            http_json("GET", "/api/health")
            return True
        except Exception:
            pass
    return False


def main():
    global force_refresh_flag
    # 仅在流式常驻时启动 stdin 监听线程
    t = threading.Thread(target=stdin_listener, daemon=True)
    t.start()

    once_mode = "--once" in sys.argv
    while True:
        with state_lock:
            do_force = force_refresh_flag
            force_refresh_flag = False
            cur_detail = selected_id
            cur_asleep = show_asleep

        try:
            if do_force:
                data = http_json("POST", "/api/devices/refresh")
            else:
                data = http_json("GET", "/api/devices")
            lines = build_lines(data, cur_detail, cur_asleep)
        except Exception as exc:
            recovered = try_autostart_daemon()
            if recovered:
                try:
                    data = http_json("GET", "/api/devices")
                    lines = build_lines(data, cur_detail, cur_asleep)
                except Exception as exc2:
                    exc = exc2
                    recovered = False
            if not recovered:
                lines = [
                    "本地采集服务未运行 (127.0.0.1:19215) | icon=⚠️ color=red",
                    "正在尝试自动拉起 PecoBatteryDaemonNative.exe，请稍后重试 | color=gray",
                    f"原因: {safe_tip(str(exc))} | color=gray",
                    "---",
                    "重新连接 | action=refresh icon=🔄 color=blue",
                ]

        emit_screen(lines)
        if once_mode:
            break

        wake_event.clear()
        wake_event.wait(timeout=POLL_SECONDS)


if __name__ == "__main__":
    main()
