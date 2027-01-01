// Native, process-private-font dialogs for the 32-bit Unicode NSIS host.
// There are no installed runtimes, registrations or persistent settings.
#define WIN32_LEAN_AND_MEAN
#define NOMINMAX
#include <windows.h>
#include <windowsx.h>
#include <commctrl.h>
#include <algorithm>
#include <new>

namespace {
constexpr wchar_t FontFace[] = L"DComEasy Report Sans";
constexpr int BodyId = 1001, CopyAllId = 1002, CopySelectionId = 1003;
constexpr COLORREF Blue = RGB(22, 119, 255), Ink = RGB(31, 41, 55);
constexpr COLORREF White = RGB(255, 255, 255), Pale = RGB(232, 242, 255);

struct DialogState {
    const wchar_t* title;
    const wchar_t* message;
    bool yesNo;
    UINT dpi = 96;
    HFONT bodyFont = nullptr, titleFont = nullptr;
    HWND body = nullptr;
    int result = -1;
    ~DialogState() {
        if (bodyFont) DeleteObject(bodyFont);
        if (titleFont) DeleteObject(titleFont);
    }
    int Scale(int value) const { return MulDiv(value, static_cast<int>(dpi), 96); }
    int DefaultId() const { return yesNo ? IDNO : IDOK; }
};

#pragma pack(push, 2)
struct EmptyTemplate {
    DLGTEMPLATE dialog { WS_POPUP | WS_CAPTION | WS_SYSMENU | DS_MODALFRAME,
        WS_EX_DLGMODALFRAME, 0, 0, 0, 360, 160 };
    WORD menu = 0, windowClass = 0, title = 0;
};
#pragma pack(pop)

HFONT MakeFont(UINT dpi, int hundredthsOfPoint, int weight) {
    return CreateFontW(-MulDiv(hundredthsOfPoint, static_cast<int>(dpi), 7200),
        0, 0, 0, weight, FALSE, FALSE, FALSE, DEFAULT_CHARSET, OUT_DEFAULT_PRECIS,
        CLIP_DEFAULT_PRECIS, CLEARTYPE_QUALITY, DEFAULT_PITCH, FontFace);
}

UINT WindowDpi(HWND window) {
    using GetDpi = UINT(WINAPI*)(HWND);
    const auto getDpi = reinterpret_cast<GetDpi>(GetProcAddress(
        GetModuleHandleW(L"user32.dll"), "GetDpiForWindow"));
    if (getDpi) return getDpi(window);
    const HDC dc = GetDC(window);
    const UINT dpi = dc ? static_cast<UINT>(GetDeviceCaps(dc, LOGPIXELSY)) : 96;
    if (dc) ReleaseDC(window, dc);
    return dpi;
}

void CopyText(HWND edit, bool all) {
    DWORD start = 0, end = 0;
    SendMessageW(edit, EM_GETSEL, reinterpret_cast<WPARAM>(&start), reinterpret_cast<LPARAM>(&end));
    const LRESULT firstLine = SendMessageW(edit, EM_GETFIRSTVISIBLELINE, 0, 0);
    if (all) SendMessageW(edit, EM_SETSEL, 0, -1);
    SendMessageW(edit, WM_COPY, 0, 0);
    if (all) {
        SendMessageW(edit, EM_SETSEL, start, end);
        const LRESULT currentLine = SendMessageW(edit, EM_GETFIRSTVISIBLELINE, 0, 0);
        SendMessageW(edit, EM_LINESCROLL, 0, firstLine - currentLine);
    }
}

HMENU CopyMenu(HWND edit) {
    const HMENU menu = CreatePopupMenu();
    if (!menu) return nullptr;
    DWORD start = 0, end = 0;
    SendMessageW(edit, EM_GETSEL, reinterpret_cast<WPARAM>(&start), reinterpret_cast<LPARAM>(&end));
    AppendMenuW(menu, MF_OWNERDRAW | (start == end ? MF_GRAYED : MF_ENABLED),
        CopySelectionId, reinterpret_cast<LPCWSTR>(L"复制所选内容    Ctrl+C"));
    AppendMenuW(menu, MF_OWNERDRAW, CopyAllId, reinterpret_cast<LPCWSTR>(L"复制全部内容"));
    return menu;
}

LRESULT CALLBACK EditProcedure(HWND edit, UINT message, WPARAM wParam, LPARAM lParam,
    UINT_PTR, DWORD_PTR) {
    if (message == WM_CONTEXTMENU) {
        POINT point { GET_X_LPARAM(lParam), GET_Y_LPARAM(lParam) };
        if (point.x == -1 && point.y == -1) {
            point = { 12, 12 };
            ClientToScreen(edit, &point);
        }
        const HMENU menu = CopyMenu(edit);
        const HWND dialog = GetParent(edit);
        const UINT selected = TrackPopupMenu(menu, TPM_RETURNCMD | TPM_RIGHTBUTTON,
            point.x, point.y, 0, dialog, nullptr);
        DestroyMenu(menu);
        if (selected) SendMessageW(dialog, WM_COMMAND, selected, 0);
        return 0;
    }
    if (message == WM_KEYDOWN && wParam == 'A' && (GetKeyState(VK_CONTROL) & 0x8000)) {
        SendMessageW(edit, EM_SETSEL, 0, -1);
        return 0;
    }
    if (message == WM_NCDESTROY) RemoveWindowSubclass(edit, EditProcedure, 1);
    return DefSubclassProc(edit, message, wParam, lParam);
}

HWND Child(HWND dialog, LPCWSTR type, LPCWSTR text, DWORD style,
    int id, HFONT font) {
    const HWND child = CreateWindowExW(0, type, text, WS_CHILD | WS_VISIBLE | style,
        0, 0, 1, 1, dialog, reinterpret_cast<HMENU>(static_cast<INT_PTR>(id)), nullptr, nullptr);
    if (child) SendMessageW(child, WM_SETFONT, reinterpret_cast<WPARAM>(font), FALSE);
    return child;
}

bool Layout(HWND dialog, DialogState& state) {
    state.dpi = WindowDpi(dialog);
    state.bodyFont = MakeFont(state.dpi, 925, FW_NORMAL);
    state.titleFont = MakeFont(state.dpi, 1200, FW_BOLD);
    if (!state.bodyFont || !state.titleFont) return false;
    SetWindowTextW(dialog, L"DComEasy");
    const HWND heading = Child(dialog, L"STATIC", state.title, SS_LEFT | SS_NOPREFIX,
        1000, state.titleFont);
    state.body = Child(dialog, L"EDIT", state.message,
        WS_TABSTOP | ES_MULTILINE | ES_READONLY | ES_AUTOVSCROLL | WS_VSCROLL,
        BodyId, state.bodyFont);
    const HWND copy = Child(dialog, L"BUTTON", L"复制全部(&C)", WS_TABSTOP | BS_OWNERDRAW,
        CopyAllId, state.bodyFont);
    const HWND accept = Child(dialog, L"BUTTON", state.yesNo ? L"是(&Y)" : L"确定(&O)",
        WS_TABSTOP | BS_OWNERDRAW, state.yesNo ? IDYES : IDOK, state.bodyFont);
    const HWND decline = state.yesNo ? Child(dialog, L"BUTTON", L"否(&N)",
        WS_TABSTOP | BS_OWNERDRAW, IDNO, state.bodyFont) : nullptr;
    if (!heading || !state.body || !copy || !accept || (state.yesNo && !decline)) return false;
    if (!SetWindowSubclass(state.body, EditProcedure, 1, 0)) return false;
    SendMessageW(state.body, EM_SETLIMITTEXT, 0, 0);
    SendMessageW(state.body, EM_SETMARGINS, EC_LEFTMARGIN | EC_RIGHTMARGIN, MAKELPARAM(0, 0));
    MONITORINFO monitor { sizeof(monitor) };
    if (!GetMonitorInfoW(MonitorFromWindow(GetParent(dialog), MONITOR_DEFAULTTOPRIMARY), &monitor))
        return false;
    const int margin = state.Scale(24), gap = state.Scale(12), buttonHeight = state.Scale(34);
    const int width = std::min<int>(state.Scale(560), monitor.rcWork.right - monitor.rcWork.left - state.Scale(32));
    const int contentWidth = width - margin * 2;
    const HDC dc = GetDC(state.body);
    const auto oldFont = SelectObject(dc, state.bodyFont);
    RECT measured { 0, 0, contentWidth - GetSystemMetrics(SM_CXVSCROLL), 0 };
    DrawTextW(dc, state.message, -1, &measured, DT_CALCRECT | DT_WORDBREAK | DT_EDITCONTROL | DT_NOPREFIX);
    SelectObject(dc, oldFont);
    ReleaseDC(state.body, dc);
    const int headingHeight = state.Scale(32), bodyY = margin + headingHeight + gap;
    const int chromeHeight = bodyY + gap + buttonHeight + margin;
    const int maxBody = std::max<int>(state.Scale(64), monitor.rcWork.bottom - monitor.rcWork.top
        - chromeHeight - state.Scale(96));
    const int bodyHeight = std::min(maxBody, std::max<int>(state.Scale(72), measured.bottom + state.Scale(14)));
    const int buttonY = bodyY + bodyHeight + gap;
    const int height = buttonY + buttonHeight + margin;
    RECT outer { 0, 0, width, height };
    AdjustWindowRectEx(&outer, static_cast<DWORD>(GetWindowLongPtrW(dialog, GWL_STYLE)), FALSE,
        static_cast<DWORD>(GetWindowLongPtrW(dialog, GWL_EXSTYLE)));
    const int outerWidth = outer.right - outer.left, outerHeight = outer.bottom - outer.top;
    RECT center = monitor.rcWork;
    const HWND owner = GetParent(dialog);
    if (owner && IsWindowVisible(owner)) GetWindowRect(owner, &center);
    const int x = std::max(monitor.rcWork.left, std::min((center.left + center.right - outerWidth) / 2,
        monitor.rcWork.right - outerWidth));
    const int y = std::max(monitor.rcWork.top, std::min((center.top + center.bottom - outerHeight) / 2,
        monitor.rcWork.bottom - outerHeight));
    SetWindowPos(dialog, nullptr, x, y, outerWidth, outerHeight, SWP_NOZORDER | SWP_NOACTIVATE);
    MoveWindow(heading, margin, margin, contentWidth, headingHeight, FALSE);
    MoveWindow(state.body, margin, bodyY, contentWidth, bodyHeight, FALSE);
    MoveWindow(copy, margin, buttonY, state.Scale(128), buttonHeight, FALSE);
    const int buttonWidth = state.Scale(88);
    MoveWindow(accept, width - margin - buttonWidth * (state.yesNo ? 2 : 1)
        - (state.yesNo ? gap : 0), buttonY, buttonWidth, buttonHeight, FALSE);
    if (decline) MoveWindow(decline, width - margin - buttonWidth, buttonY, buttonWidth, buttonHeight, FALSE);
    SendMessageW(dialog, DM_SETDEFID, state.DefaultId(), 0);
    return true;
}

void PaintItem(const DRAWITEMSTRUCT& item, const DialogState& state) {
    const bool menu = item.CtlType == ODT_MENU;
    const bool selected = (item.itemState & ODS_SELECTED) != 0;
    const bool primary = !menu && static_cast<int>(item.CtlID) == state.DefaultId();
    const bool disabled = (item.itemState & ODS_DISABLED) != 0;
    const COLORREF background = primary ? Blue : selected ? Pale : White;
    const HBRUSH brush = CreateSolidBrush(background);
    FillRect(item.hDC, &item.rcItem, brush);
    DeleteObject(brush);
    if (!menu) {
        const HBRUSH border = CreateSolidBrush(primary ? Blue : RGB(190, 210, 235));
        FrameRect(item.hDC, &item.rcItem, border);
        DeleteObject(border);
    }
    SetBkMode(item.hDC, TRANSPARENT);
    SetTextColor(item.hDC, disabled ? RGB(140, 148, 160) : primary ? White : Ink);
    const auto oldFont = SelectObject(item.hDC, state.bodyFont);
    wchar_t caption[80] {};
    LPCWSTR text = reinterpret_cast<LPCWSTR>(item.itemData);
    if (!menu) {
        GetWindowTextW(item.hwndItem, caption, ARRAYSIZE(caption));
        text = caption;
    }
    RECT bounds = item.rcItem;
    bounds.left += state.Scale(12);
    bounds.right -= state.Scale(12);
    DrawTextW(item.hDC, text, -1, &bounds, DT_SINGLELINE | DT_VCENTER
        | (menu ? DT_LEFT | DT_NOPREFIX : DT_CENTER)
        | ((item.itemState & ODS_NOACCEL) ? DT_HIDEPREFIX : 0));
    SelectObject(item.hDC, oldFont);
    if ((item.itemState & ODS_FOCUS) && !(item.itemState & ODS_NOFOCUSRECT)) {
        bounds = item.rcItem;
        InflateRect(&bounds, -state.Scale(4), -state.Scale(4));
        DrawFocusRect(item.hDC, &bounds);
    }
}

INT_PTR CALLBACK DialogProcedure(HWND dialog, UINT message, WPARAM wParam, LPARAM lParam) {
    auto* state = reinterpret_cast<DialogState*>(GetWindowLongPtrW(dialog, DWLP_USER));
    if (message == WM_INITDIALOG) {
        state = reinterpret_cast<DialogState*>(lParam);
        SetWindowLongPtrW(dialog, DWLP_USER, lParam);
        if (!Layout(dialog, *state)) EndDialog(dialog, -1);
        return FALSE;
    }
    if (!state) return FALSE;
    switch (message) {
    case WM_SHOWWINDOW:
        // WM_INITDIALOG also runs for hidden verification windows. Focus is
        // assigned only when the real modal dialog is about to be displayed.
        if (wParam) PostMessageW(dialog, WM_NEXTDLGCTL,
            reinterpret_cast<WPARAM>(GetDlgItem(dialog, state->DefaultId())), TRUE);
        break;
    case WM_COMMAND: {
        const int id = LOWORD(wParam);
        if (id == CopyAllId || id == CopySelectionId) {
            CopyText(state->body, id == CopyAllId);
            return TRUE;
        }
        if (id == IDCANCEL || id == IDOK || (state->yesNo && (id == IDYES || id == IDNO))) {
            // Dialog manager may translate Enter into IDOK for an owner-drawn
            // default button; never interpret that as Yes.
            state->result = id == IDCANCEL || (state->yesNo && id == IDOK) ? state->DefaultId() : id;
            EndDialog(dialog, state->result);
            return TRUE;
        }
        break;
    }
    case WM_CLOSE:
        state->result = state->DefaultId();
        EndDialog(dialog, state->result);
        return TRUE;
    case WM_CTLCOLORDLG:
    case WM_CTLCOLORSTATIC:
    case WM_CTLCOLOREDIT:
        SetTextColor(reinterpret_cast<HDC>(wParam),
            GetDlgCtrlID(reinterpret_cast<HWND>(lParam)) == 1000 ? Blue : Ink);
        SetBkColor(reinterpret_cast<HDC>(wParam), White);
        return reinterpret_cast<INT_PTR>(GetStockObject(WHITE_BRUSH));
    case WM_DRAWITEM:
        PaintItem(*reinterpret_cast<DRAWITEMSTRUCT*>(lParam), *state);
        return TRUE;
    case WM_MEASUREITEM: {
        auto* item = reinterpret_cast<MEASUREITEMSTRUCT*>(lParam);
        if (item->CtlType == ODT_MENU) {
            item->itemWidth = state->Scale(220);
            item->itemHeight = state->Scale(32);
            return TRUE;
        }
        break;
    }
    }
    return FALSE;
}

constexpr int UndoId = 2001, CutId = 2002, PasteId = 2003, DeleteId = 2004, SelectAllId = 2005;

HMENU EditableMenu(HWND edit) {
    const HMENU menu = CreatePopupMenu();
    if (!menu) return nullptr;
    DWORD start = 0, end = 0;
    SendMessageW(edit, EM_GETSEL, reinterpret_cast<WPARAM>(&start), reinterpret_cast<LPARAM>(&end));
    const bool selected = start != end;
    const bool editable = !(GetWindowLongPtrW(edit, GWL_STYLE) & ES_READONLY) && IsWindowEnabled(edit);
    const auto add = [menu](UINT id, LPCWSTR caption, bool enabled) {
        AppendMenuW(menu, MF_OWNERDRAW | (enabled ? MF_ENABLED : MF_GRAYED), id,
            reinterpret_cast<LPCWSTR>(caption));
    };
    add(UndoId, L"撤销    Ctrl+Z", editable && SendMessageW(edit, EM_CANUNDO, 0, 0));
    AppendMenuW(menu, MF_SEPARATOR, 0, nullptr);
    add(CutId, L"剪切    Ctrl+X", editable && selected);
    add(CopySelectionId, L"复制    Ctrl+C", selected);
    add(PasteId, L"粘贴    Ctrl+V", editable && IsClipboardFormatAvailable(CF_UNICODETEXT));
    add(DeleteId, L"删除    Delete", editable && selected);
    AppendMenuW(menu, MF_SEPARATOR, 0, nullptr);
    add(SelectAllId, L"全选    Ctrl+A", GetWindowTextLengthW(edit) > 0);
    return menu;
}

void EditCommand(HWND edit, UINT command) {
    switch (command) {
    case UndoId: SendMessageW(edit, WM_UNDO, 0, 0); break;
    case CutId: SendMessageW(edit, WM_CUT, 0, 0); break;
    case CopySelectionId: SendMessageW(edit, WM_COPY, 0, 0); break;
    case PasteId: SendMessageW(edit, WM_PASTE, 0, 0); break;
    case DeleteId: SendMessageW(edit, WM_CLEAR, 0, 0); break;
    case SelectAllId: SendMessageW(edit, EM_SETSEL, 0, -1); break;
    }
}

LRESULT CALLBACK EditableProcedure(HWND edit, UINT message, WPARAM wParam, LPARAM lParam,
    UINT_PTR, DWORD_PTR reference) {
    const auto* state = reinterpret_cast<DialogState*>(reference);
    if (message == WM_CONTEXTMENU) {
        POINT point { GET_X_LPARAM(lParam), GET_Y_LPARAM(lParam) };
        if (point.x == -1 && point.y == -1) {
            point = { 12, 12 };
            ClientToScreen(edit, &point);
        }
        const HMENU menu = EditableMenu(edit);
        if (menu) {
            const UINT chosen = TrackPopupMenu(menu, TPM_RETURNCMD | TPM_RIGHTBUTTON,
                point.x, point.y, 0, edit, nullptr);
            DestroyMenu(menu);
            if (chosen) EditCommand(edit, chosen);
        }
        return 0;
    }
    if (message == WM_DRAWITEM) {
        PaintItem(*reinterpret_cast<DRAWITEMSTRUCT*>(lParam), *state);
        return TRUE;
    }
    if (message == WM_MEASUREITEM) {
        auto* item = reinterpret_cast<MEASUREITEMSTRUCT*>(lParam);
        item->itemWidth = state->Scale(200);
        item->itemHeight = state->Scale(30);
        return TRUE;
    }
    if (message == WM_KEYDOWN && wParam == 'A' && (GetKeyState(VK_CONTROL) & 0x8000)) {
        SendMessageW(edit, EM_SETSEL, 0, -1);
        return 0;
    }
    if (message == WM_NCDESTROY) {
        RemoveWindowSubclass(edit, EditableProcedure, 2);
        delete state;
    }
    return DefSubclassProc(edit, message, wParam, lParam);
}
} // namespace

extern "C" int __stdcall ShowDialogW(HWND owner, const wchar_t* title,
    const wchar_t* message, int yesNo) {
    if (!title || !message) return -1;
    HMODULE module = nullptr;
    if (!GetModuleHandleExW(GET_MODULE_HANDLE_EX_FLAG_FROM_ADDRESS | GET_MODULE_HANDLE_EX_FLAG_UNCHANGED_REFCOUNT,
        reinterpret_cast<LPCWSTR>(&ShowDialogW), &module)) return -1;
    DialogState state { title, message, yesNo != 0 };
    const EmptyTemplate definition;
    return static_cast<int>(DialogBoxIndirectParamW(module, &definition.dialog, owner,
        DialogProcedure, reinterpret_cast<LPARAM>(&state)));
}

extern "C" int __stdcall AttachEditMenu(HWND edit) {
    if (!IsWindow(edit)) return 0;
    DWORD_PTR existing = 0;
    if (GetWindowSubclass(edit, EditableProcedure, 2, &existing)) return 1;
    // NSIS System owns the initial LoadLibrary reference. A subclass must stay
    // callable even after System releases that reference, until process exit.
    HMODULE module = nullptr;
    if (!GetModuleHandleExW(GET_MODULE_HANDLE_EX_FLAG_FROM_ADDRESS | GET_MODULE_HANDLE_EX_FLAG_PIN,
        reinterpret_cast<LPCWSTR>(&AttachEditMenu), &module)) return 0;
    auto* state = new (std::nothrow) DialogState { L"", L"", false };
    if (!state) return 0;
    state->dpi = WindowDpi(edit);
    state->bodyFont = MakeFont(state->dpi, 900, FW_NORMAL);
    if (!state->bodyFont || !SetWindowSubclass(edit, EditableProcedure, 2, reinterpret_cast<DWORD_PTR>(state))) {
        delete state;
        return 0;
    }
    return 1;
}
