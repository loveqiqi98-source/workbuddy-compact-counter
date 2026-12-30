# -*- coding: utf-8 -*-
"""WorkBuddy 压缩计数悬浮窗（只读本地会话数据，不联网、不修改 WorkBuddy）。"""
import ctypes
import ctypes.wintypes as wt
import glob
import json
import os
import sqlite3
import sys
import time

user32 = ctypes.windll.user32
gdi32 = ctypes.windll.gdi32
kernel32 = ctypes.windll.kernel32
kernel32.GetModuleHandleW.restype = wt.HMODULE

user32.CreateWindowExW.restype = wt.HWND
LRESULT = ctypes.c_ssize_t
user32.DefWindowProcW.restype = LRESULT
user32.GetDC.restype = wt.HDC
user32.CreatePopupMenu.restype = wt.HMENU
user32.LoadCursorW.restype = wt.HICON
gdi32.CreateCompatibleDC.restype = wt.HDC
gdi32.CreateCompatibleBitmap.restype = wt.HBITMAP
gdi32.SelectObject.restype = wt.HGDIOBJ
gdi32.CreateSolidBrush.restype = wt.HBRUSH
gdi32.CreateFontW.restype = wt.HFONT

WNDPROC = ctypes.WINFUNCTYPE(LRESULT, wt.HWND, wt.UINT, wt.WPARAM, wt.LPARAM)
ENUMPROC = ctypes.WINFUNCTYPE(wt.BOOL, wt.HWND, wt.LPARAM)


class WNDCLASSEXW(ctypes.Structure):
    _fields_ = [
        ("cbSize", wt.UINT), ("style", wt.UINT), ("lpfnWndProc", WNDPROC),
        ("cbClsExtra", ctypes.c_int), ("cbWndExtra", ctypes.c_int),
        ("hInstance", wt.HINSTANCE), ("hIcon", wt.HICON), ("hCursor", wt.HICON),
        ("hbrBackground", wt.HBRUSH), ("lpszMenuName", wt.LPCWSTR),
        ("lpszClassName", wt.LPCWSTR), ("hIconSm", wt.HICON),
    ]


class MSG(ctypes.Structure):
    _fields_ = [
        ("hwnd", wt.HWND), ("message", wt.UINT), ("wParam", wt.WPARAM),
        ("lParam", wt.LPARAM), ("time", wt.DWORD), ("pt", wt.POINT),
    ]


class PAINTSTRUCT(ctypes.Structure):
    _fields_ = [
        ("hdc", wt.HDC), ("fErase", wt.BOOL), ("rcPaint", wt.RECT),
        ("fRestore", wt.BOOL), ("fIncUpdate", wt.BOOL), ("rgbReserved", ctypes.c_byte * 32),
    ]


user32.CreateWindowExW.argtypes = [
    wt.DWORD, wt.LPCWSTR, wt.LPCWSTR, wt.DWORD, ctypes.c_int, ctypes.c_int,
    ctypes.c_int, ctypes.c_int, wt.HWND, wt.HMENU, wt.HINSTANCE, ctypes.c_void_p]
user32.RegisterClassExW.argtypes = [ctypes.POINTER(WNDCLASSEXW)]
user32.GetMessageW.argtypes = [ctypes.POINTER(MSG), wt.HWND, wt.UINT, wt.UINT]
user32.SetWindowPos.argtypes = [wt.HWND, wt.HWND, ctypes.c_int, ctypes.c_int,
                                ctypes.c_int, ctypes.c_int, wt.UINT]
user32.ShowWindow.argtypes = [wt.HWND, ctypes.c_int]
user32.SetWindowLongPtrW.argtypes = [wt.HWND, ctypes.c_int, ctypes.c_ssize_t]
user32.SetWindowLongPtrW.restype = ctypes.c_ssize_t
user32.SetWindowRgn.argtypes = [wt.HWND, wt.HRGN, wt.BOOL]
gdi32.CreateRoundRectRgn.argtypes = [ctypes.c_int] * 6
gdi32.CreateRoundRectRgn.restype = wt.HRGN
gdi32.FrameRgn.argtypes = [wt.HDC, wt.HRGN, wt.HBRUSH, ctypes.c_int, ctypes.c_int]
user32.InvalidateRect.argtypes = [wt.HWND, ctypes.POINTER(wt.RECT), wt.BOOL]
user32.GetWindowRect.argtypes = [wt.HWND, ctypes.POINTER(wt.RECT)]
user32.ClientToScreen.argtypes = [wt.HWND, ctypes.POINTER(wt.POINT)]
user32.TrackPopupMenu.argtypes = [wt.HMENU, wt.UINT, ctypes.c_int, ctypes.c_int,
                                  ctypes.c_int, wt.HWND, ctypes.c_void_p]
user32.BeginPaint.argtypes = [wt.HWND, ctypes.POINTER(PAINTSTRUCT)]
user32.BeginPaint.restype = wt.HDC
user32.EndPaint.argtypes = [wt.HWND, ctypes.POINTER(PAINTSTRUCT)]
user32.FillRect.argtypes = [wt.HDC, ctypes.POINTER(wt.RECT), wt.HBRUSH]
gdi32.TextOutW.argtypes = [wt.HDC, ctypes.c_int, ctypes.c_int, wt.LPCWSTR, ctypes.c_int]
user32.AppendMenuW.argtypes = [wt.HMENU, wt.UINT, ctypes.c_void_p, wt.LPCWSTR]
gdi32.GetTextExtentPoint32W.argtypes = [wt.HDC, wt.LPCWSTR, ctypes.c_int, ctypes.POINTER(wt.SIZE)]
gdi32.SetBkMode.argtypes = [wt.HDC, ctypes.c_int]
user32.DefWindowProcW.argtypes = [wt.HWND, wt.UINT, wt.WPARAM, wt.LPARAM]
user32.SetCapture.argtypes = [wt.HWND]
user32.SetTimer.argtypes = [wt.HWND, wt.UINT, wt.UINT, ctypes.c_void_p]
gdi32.SelectObject.argtypes = [wt.HDC, wt.HGDIOBJ]
gdi32.CreateCompatibleDC.argtypes = [wt.HDC]
gdi32.CreateCompatibleBitmap.argtypes = [wt.HDC, ctypes.c_int, ctypes.c_int]
gdi32.BitBlt.argtypes = [wt.HDC, ctypes.c_int, ctypes.c_int, ctypes.c_int, ctypes.c_int,
                         wt.HDC, ctypes.c_int, ctypes.c_int, wt.DWORD]
gdi32.CreateFontW.argtypes = [ctypes.c_int] * 5 + [wt.DWORD] * 3 + [wt.DWORD] * 5 + [wt.LPCWSTR]
gdi32.SetTextColor.argtypes = [wt.HDC, wt.COLORREF]
gdi32.CreateSolidBrush.argtypes = [wt.COLORREF]
gdi32.DeleteObject.argtypes = [wt.HGDIOBJ]
gdi32.DeleteDC.argtypes = [wt.HDC]

HOME = os.environ.get("WORKBUDDY_HOME") or os.path.join(os.environ["USERPROFILE"], ".workbuddy")
DATA_DIR = os.path.join(os.environ["LOCALAPPDATA"], "WorkBuddyCompactCounter")
POS_FILE = os.path.join(DATA_DIR, "window.json")
STATUS_FILE = os.path.join(DATA_DIR, "status.txt")
import card_ui
WIDTH, HEIGHT = card_ui.W, card_ui.H
WM_TIMER, WM_PAINT, WM_LBUTTONDOWN, WM_LBUTTONUP, WM_MOUSEMOVE, WM_RBUTTONUP = 0x0113, 0x000F, 0x0201, 0x0202, 0x0200, 0x0205
WS_POPUP, WS_VISIBLE, WS_EX_LAYERED, WS_EX_TOOLWINDOW = 0x80000000, 0x10000000, 0x00080000, 0x00000080
GWLP_HWNDPARENT = -8
CORNER = 16
SWP_NOSIZE, SWP_NOACTIVATE, SWP_NOZORDER = 0x0001, 0x0010, 0x0004
TPM_RETURNCMD = 0x0100
SM_XVIRTUALSCREEN, SM_YVIRTUALSCREEN = 76, 77
SM_CXVIRTUALSCREEN, SM_CYVIRTUALSCREEN = 78, 79
MARGIN = 10
SNAP_RANGE = 24

# 缓存：jsonl 路径 -> (size, mtime, 已统计的压缩事件 id 集合)
_cache = {}
_state = {
    "title": "等待会话", "compactions": 0, "used": 0, "size": 300000,
    "session": "", "count": 0, "updated": 0,
}


def fmt_tokens(n):
    if n >= 10000:
        return "%.2f 万" % (n / 10000.0)
    return str(int(n))


def find_workbuddy_window():
    """返回 WorkBuddy 主窗口句柄及矩形（可见、非最小化、尺寸足够，优先前台窗口）。"""
    found = []
    fg = user32.GetForegroundWindow()
    def cb(hwnd, _):
        if not user32.IsWindowVisible(hwnd) or user32.IsIconic(hwnd):
            return True
        rect = wt.RECT()
        user32.GetWindowRect(hwnd, ctypes.byref(rect))
        if rect.right - rect.left >= 500 and rect.bottom - rect.top >= 300:
            buf = ctypes.create_unicode_buffer(256)
            user32.GetWindowTextW(hwnd, buf, 256)
            title = buf.value
            if title == "WorkBuddy":
                found.append((hwnd, rect))
        return True
    user32.EnumWindows(ENUMPROC(cb), 0)
    if not found:
        return None, None
    for hwnd, rect in found:
        if hwnd == fg:
            return hwnd, rect
    return found[0]


def count_compactions(session_id):
    """统计某会话 JSONL 中 contextWindow 切换（压缩）次数，按事件 id 去重。"""
    total = set()
    root = os.path.join(HOME, "projects")
    for path in glob.glob(os.path.join(root, "**", "*.jsonl"), recursive=True):
        try:
            st = os.stat(path)
            sig = (st.st_size, st.st_mtime_ns)
            if path in _cache and _cache[path][:2] == sig:
                total |= _cache[path][2]
                continue
            ids = set()
            with open(path, "r", encoding="utf-8", errors="replace") as fh:
                for line in fh:
                    if '"session-meta"' not in line and '"compacted"' not in line:
                        continue
                    try:
                        d = json.loads(line)
                    except Exception:
                        continue
                    if d.get("sessionId") != session_id:
                        continue
                    t = d.get("type")
                    hit = (t == "session-meta" and isinstance(d.get("contextWindow"), dict)
                           and d["contextWindow"].get("previousId")) or t == "compacted"
                    if hit:
                        ids.add(d.get("id") or "%s|%s" % (d.get("timestamp"), d.get("parentId")))
            _cache[path] = (sig[0], sig[1], ids)
            total |= ids
        except OSError:
            continue
    return len(total)


def collect():
    """从 WorkBuddy 本地数据库与日志读取当前会话统计。"""
    db = os.path.join(HOME, "workbuddy.db")
    if not os.path.exists(db):
        return
    try:
        conn = sqlite3.connect("file:" + db.replace("\\", "/") + "?mode=ro", uri=True, timeout=1)
        row = conn.execute(
            "SELECT id, title, custom_title, context_window, last_activity_at, updated_at "
            "FROM sessions WHERE deleted_at IS NULL "
            "ORDER BY COALESCE(last_activity_at, updated_at) DESC LIMIT 1"
        ).fetchone()
        usage = None
        if row:
            usage = conn.execute(
                "SELECT used, size FROM session_usage WHERE session_id=?", (row[0],)
            ).fetchone()
        conn.close()
    except Exception as e:
        _state["title"] = "读取失败: %s" % str(e)[:30]
        return
    if not row:
        _state["title"] = "暂无会话"
        return
    sid, title, custom, win, last_act, updated = row
    used = usage[0] if usage else 0
    size = (usage[1] if usage and usage[1] else 0) or win or 300000
    _state.update({
        "session": sid,
        "title": custom or title or sid[:8],
        "used": int(used or 0),
        "size": int(size),
        "compactions": count_compactions(sid),
        "updated": int(time.time()),
    })


DEFAULT_ANCHOR = {"side": "right", "dx": MARGIN, "dy": 36}


def load_anchor():
    try:
        with open(POS_FILE, "r", encoding="utf-8") as fh:
            d = json.load(fh)
            if "side" in d and "dx" in d and "dy" in d:
                return {"side": d["side"], "dx": int(d["dx"]), "dy": int(d["dy"])}
            # 兼容旧版绝对坐标配置
            if "x" in d and "y" in d:
                return None
    except Exception:
        pass
    return None


def save_anchor(anchor):
    try:
        os.makedirs(DATA_DIR, exist_ok=True)
        with open(POS_FILE, "w", encoding="utf-8") as fh:
            json.dump(anchor, fh)
    except Exception:
        pass


def clamp(x, y):
    vx = user32.GetSystemMetrics(SM_XVIRTUALSCREEN)
    vy = user32.GetSystemMetrics(SM_YVIRTUALSCREEN)
    vw = user32.GetSystemMetrics(SM_CXVIRTUALSCREEN)
    vh = user32.GetSystemMetrics(SM_CYVIRTUALSCREEN)
    return (max(vx + 4, min(x, vx + vw - WIDTH - 4)),
            max(vy + 4, min(y, vy + vh - HEIGHT - 4)))


def anchor_position(anchor, wb_rect):
    """按相对锚点计算卡片位置，同时保证不超出屏幕。"""
    side = anchor['side']
    if side == 'free':
        return clamp(anchor['dx'], anchor['dy'])
    if side in ('top', 'bottom'):
        y = wb_rect.top - HEIGHT - MARGIN if side == 'top' else wb_rect.bottom + MARGIN
        return clamp(wb_rect.left + anchor['dx'], y)
    if side == 'left':
        x = wb_rect.left - WIDTH - anchor["dx"]
    else:
        x = wb_rect.right + anchor["dx"]
    y = wb_rect.top + anchor["dy"]
    return clamp(x, y)


def anchor_from_drag(x, y, wb_rect):
    """把拖动后的绝对位置换算成相对 WorkBuddy 的锚点，并在靠近边缘时吸附。"""
    free = dict(side='free', dx=x, dy=y)
    if not wb_rect or user32.GetKeyState(16) & 0x8000:
        return free
    r = wb_rect
    options = []
    if y < r.bottom and y + HEIGHT > r.top:
        for side, edge in [('left', r.left-WIDTH-MARGIN), ('right', r.right+MARGIN)]:
            if abs(x-edge) <= SNAP_RANGE and clamp(edge,y)==(edge,y):
                options.append((abs(x-edge), dict(side=side, dx=MARGIN, dy=y-r.top)))
    if x < r.right and x + WIDTH > r.left:
        for side, edge in [('top', r.top-HEIGHT-MARGIN), ('bottom', r.bottom+MARGIN)]:
            if abs(y-edge) <= SNAP_RANGE and clamp(x,edge)==(x,edge):
                options.append((abs(y-edge), dict(side=side, dx=x-r.left, dy=MARGIN)))
    return min(options, key=lambda item:item[0])[1] if options else free


def truncate(text, font, hdc, max_px):
    out = ""
    sz = wt.SIZE()
    for ch in text:
        trial = out + ch
        gdi32.GetTextExtentPoint32W(hdc, trial, len(trial), ctypes.byref(sz))
        if sz.cx > max_px:
            return out.rstrip() + "…"
        out = trial
    return out


def draw(hwnd):
    ps = PAINTSTRUCT()
    hdc = user32.BeginPaint(hwnd, ctypes.byref(ps))
    mem = gdi32.CreateCompatibleDC(hdc)
    bmp = gdi32.CreateCompatibleBitmap(hdc, WIDTH, HEIGHT)
    old = gdi32.SelectObject(mem, bmp)
    bg = gdi32.CreateSolidBrush(0xF8F9FA)      # BGR 浅底
    border = gdi32.CreateSolidBrush(0xD8DEE6)
    bar_bg = gdi32.CreateSolidBrush(0xE6EBF1)
    pct = min(100.0, _state["used"] * 100.0 / max(1, _state["size"]))
    color = 0x2A9D32 if pct < 80 else (0x22A2D2 if pct < 95 else 0x2E44CF)  # BGR 绿/黄/红
    bar_fill = gdi32.CreateSolidBrush(color)

    def rect(x, y, w, h, brush):
        r = wt.RECT(x, y, x + w, y + h)
        user32.FillRect(mem, ctypes.byref(r), brush)

    def text(x, y, s, height, bold, rgb):
        font = gdi32.CreateFontW(-height, 0, 0, 0, 700 if bold else 400, 0, 0, 0,
                                 1, 0, 0, 0x22, 0, "Microsoft YaHei UI")
        of = gdi32.SelectObject(mem, font)
        gdi32.SetBkMode(mem, 1)
        gdi32.SetTextColor(mem, rgb)
        gdi32.TextOutW(mem, x, y, s, len(s))
        gdi32.SelectObject(mem, of)
        gdi32.DeleteObject(font)

    rect(0, 0, WIDTH, HEIGHT, bg)
    region = gdi32.CreateRoundRectRgn(0, 0, WIDTH + 1, HEIGHT + 1, CORNER * 2, CORNER * 2)
    gdi32.FrameRgn(mem, region, border, 1, 1)
    gdi32.DeleteObject(region)

    text(12, 10, truncate(_state["title"], None, mem, WIDTH - 24), 13, True, 0x232323)
    text(12, 32, "压缩 %d 次" % _state["compactions"], 18, True, 0xC2812F)
    detail = "当前 Token %s (%.1f%%) · 上限 %s" % (
        fmt_tokens(_state["used"]), pct, fmt_tokens(_state["size"]))
    text(12, 62, truncate(detail, None, mem, WIDTH - 24), 11, False, 0x606060)
    rect(12, 86, WIDTH - 24, 8, bar_bg)
    rect(12, 86, int((WIDTH - 24) * pct / 100.0), 8, bar_fill)
    mode = {'left':'左侧吸附','right':'右侧吸附','top':'顶部吸附','bottom':'底部吸附','free':'自由移动'}.get((_anchor or {}).get('side'), '等待窗口')
    text(12, 99, mode + '   ·   按住 Shift 拖动可忽略吸附', 12, False, 0x796957)

    gdi32.BitBlt(hdc, 0, 0, WIDTH, HEIGHT, mem, 0, 0, 0x00CC0020)
    gdi32.SelectObject(mem, old)
    gdi32.DeleteObject(bmp)
    gdi32.DeleteDC(mem)
    for brush in (bg, border, bar_bg, bar_fill):
        gdi32.DeleteObject(brush)
    user32.EndPaint(hwnd, ctypes.byref(ps))


_image = None
_drag = None
_hidden = False
_anchor = load_anchor()
if _anchor and _anchor['side'] in ('left','right') and _anchor['dx'] != MARGIN:
    _anchor = None

def refresh(hwnd):
    global _image
    _image = card_ui.render(_state, (_anchor or {}).get('side'))
    user32.InvalidateRect(hwnd, None, False)
_owner = None


def dock(hwnd):
    """根据 WorkBuddy 窗口状态显隐、归属其窗口层级并吸附跟随。"""
    global _anchor, _hidden, _owner
    hw, rect = find_workbuddy_window()
    if hw is None:
        user32.ShowWindow(hwnd, 0)
        _hidden = False  # WorkBuddy 关闭后重置本次隐藏，下次打开自动显示
        _owner = None
        return
    if _hidden:
        user32.ShowWindow(hwnd, 0)
        return
    if _anchor is None:
        _anchor = dict(DEFAULT_ANCHOR)
        # 右侧空间不足则自动吸附到左侧
        if rect.right + MARGIN + WIDTH > user32.GetSystemMetrics(0):
            _anchor["side"] = "left"
        save_anchor(_anchor)
    if _owner != hw:
        # 归属 WorkBuddy 窗口：不全局置顶，WorkBuddy 在下层时卡片同步在下层
        user32.SetWindowLongPtrW(hwnd, GWLP_HWNDPARENT, hw)
        _owner = hw
    x, y = anchor_position(_anchor, rect)
    current = wt.RECT()
    user32.GetWindowRect(hwnd, ctypes.byref(current))
    if (x, y) != (current.left, current.top):
        user32.SetWindowPos(hwnd, None, x, y, 0, 0, SWP_NOSIZE | SWP_NOACTIVATE | SWP_NOZORDER)
    if not user32.IsWindowVisible(hwnd):
        user32.ShowWindow(hwnd, 8)


def wndproc(hwnd, msg, wparam, lparam):
    global _drag, _hidden, _anchor
    if msg == WM_PAINT:
        if _image is None:
            draw(hwnd)
        else:
            ps = PAINTSTRUCT()
            dc = user32.BeginPaint(hwnd, ctypes.byref(ps))
            try:
                _image.draw(dc, (0,0,WIDTH,HEIGHT))
            finally:
                user32.EndPaint(hwnd, ctypes.byref(ps))
        return 0
    if msg == WM_TIMER:
        if _drag is not None:
            return 0
        if wparam == 1:
            if not user32.IsWindowVisible(hwnd): return 0
            collect()
            refresh(hwnd)
            try:
                os.makedirs(DATA_DIR, exist_ok=True)
                with open(STATUS_FILE, "w", encoding="utf-8") as fh:
                    fh.write("session=%s\ncompactions=%d\nused=%d\nsize=%d\nupdated=%d\n" % (
                        _state["session"], _state["compactions"], _state["used"],
                        _state["size"], _state["updated"]))
            except Exception:
                pass
        else:
            dock(hwnd)
        return 0
    if msg == WM_LBUTTONDOWN:
        cx,cy=lparam & 65535,(lparam>>16)&65535
        if 189<=cy<=216 and 19<=cx<=245:
            card_ui.period=min(3,max(0,(cx-21)//55))
            refresh(hwnd)
            return 0
        if 334<=cy<=357 and 160<=cx<=245:
            user32.MessageBoxW(wt.HWND(hwnd),card_ui.summary,'本机模型费用预估 · '+['今日','本周','本月','累计'][card_ui.period],0)
            return 0
        if 10<=cy<=39 and cx>=222:
            _hidden=True
            user32.ShowWindow(hwnd,0)
            return 0
        if 10<=cy<=39 and 190<=cx<222:
            return wndproc(hwnd,WM_RBUTTONUP,wparam,lparam)
        r, pt = wt.RECT(), wt.POINT()
        user32.GetWindowRect(hwnd, ctypes.byref(r))
        user32.GetCursorPos(ctypes.byref(pt))
        _drag = (pt.x-r.left, pt.y-r.top, pt.x, pt.y)
        user32.SetCapture(hwnd)
        return 0
    if msg in (WM_MOUSEMOVE, WM_LBUTTONUP) and _drag:
        pt = wt.POINT()
        user32.GetCursorPos(ctypes.byref(pt))
        x, y = clamp(pt.x-_drag[0], pt.y-_drag[1])
        if msg == WM_MOUSEMOVE:
            user32.SetWindowPos(hwnd, None, x, y, 0, 0, SWP_NOSIZE | SWP_NOACTIVATE | SWP_NOZORDER)
        else:
            if max(abs(pt.x-_drag[2]), abs(pt.y-_drag[3])) >= 3:
                _anchor = anchor_from_drag(x, y, find_workbuddy_window()[1])
                save_anchor(_anchor)
            _drag = None
            user32.ReleaseCapture()
            dock(hwnd)
            user32.InvalidateRect(hwnd, None, False)
        return 0
    if msg == 0x0215:  # WM_CAPTURECHANGED
        _drag = None
        return 0
    if msg == WM_RBUTTONUP:
        menu = user32.CreatePopupMenu()
        user32.AppendMenuW(menu, 0x0000, 1, "暂停显示" if not _hidden else "恢复显示")
        user32.AppendMenuW(menu, 0x0000, 3, "重新吸附到 WorkBuddy")
        user32.AppendMenuW(menu, 0x0000, 2, "退出计数器")
        pt = wt.POINT(wt.DWORD(lparam & 0xFFFF).value, wt.DWORD((lparam >> 16) & 0xFFFF).value)
        user32.ClientToScreen(hwnd, ctypes.byref(pt))
        choice = user32.TrackPopupMenu(menu, TPM_RETURNCMD, pt.x, pt.y, 0, hwnd, None)
        user32.DestroyMenu(menu)
        if choice == 1:
            _hidden = not _hidden
            user32.ShowWindow(hwnd, 0 if _hidden else 4)
        elif choice == 3:
            _anchor = dict(DEFAULT_ANCHOR)
            _, wb = find_workbuddy_window()
            if wb and wb.right + MARGIN + WIDTH > user32.GetSystemMetrics(0):
                _anchor["side"] = "left"
            save_anchor(_anchor)
            dock(hwnd)
        elif choice == 2:
            user32.PostQuitMessage(0)
        return 0
    return user32.DefWindowProcW(hwnd, msg, wparam, lparam)


def main():
    os.makedirs(DATA_DIR, exist_ok=True)
    with open(os.path.join(DATA_DIR, "counter.pid"), "w", encoding="utf-8") as fh:
        fh.write(str(os.getpid()))
    wc = WNDCLASSEXW()
    wc.cbSize = ctypes.sizeof(WNDCLASSEXW)
    wc.lpfnWndProc = WNDPROC(wndproc)
    wc.hInstance = kernel32.GetModuleHandleW(None)
    wc.hCursor = user32.LoadCursorW(None, 32512)  # IDC_ARROW
    wc.lpszClassName = "WorkBuddyCompactCounterClass"
    if not user32.RegisterClassExW(ctypes.byref(wc)):
        return 1
    hwnd = user32.CreateWindowExW(
        WS_EX_LAYERED | WS_EX_TOOLWINDOW,
        "WorkBuddyCompactCounterClass", "WorkBuddy 压缩计数器",
        WS_POPUP, 0, 0, WIDTH, HEIGHT, None, None, wc.hInstance, None)
    if not hwnd:
        return 1
    region = gdi32.CreateRoundRectRgn(0, 0, WIDTH + 1, HEIGHT + 1, CORNER * 2, CORNER * 2)
    user32.SetWindowRgn(hwnd, region, True)  # 圆角裁剪，SetWindowRgn 接管 region 所有权
    user32.SetLayeredWindowAttributes(hwnd, 0, 255, 0x00000002)
    collect()
    refresh(hwnd)
    user32.SetTimer(hwnd, 1, 1000, None)   # 数据刷新
    dock(hwnd)
    user32.SetTimer(hwnd, 2, 80, None)    # 吸附跟随 / 自动显隐
    msg = MSG()
    while user32.GetMessageW(ctypes.byref(msg), None, 0, 0) > 0:
        user32.TranslateMessage(ctypes.byref(msg))
        user32.DispatchMessageW(ctypes.byref(msg))
    return 0


if __name__ == "__main__":
    sys.exit(main())
