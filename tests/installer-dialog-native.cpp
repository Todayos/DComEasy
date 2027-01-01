// All windows stay hidden. Clipboard requests are intercepted before they
// reach Windows; the user's desktop, selection and clipboard are untouched.
#include "../scripts/installer/native/Dialog.cpp"
#include <cstdio>
#include <string>
#include <vector>

static int failures = 0;
static void Check(bool condition, const char* description) {
    if (!condition) { std::printf("FAIL: %s\n", description); ++failures; }
}

static std::wstring copied;
static int copyRequests = 0;
static LRESULT CALLBACK InterceptCopy(HWND window, UINT message, WPARAM wParam, LPARAM lParam,
    UINT_PTR, DWORD_PTR) {
    if (message == WM_COPY) {
        DWORD start = 0, end = 0;
        SendMessageW(window, EM_GETSEL, reinterpret_cast<WPARAM>(&start), reinterpret_cast<LPARAM>(&end));
        std::vector<wchar_t> text(static_cast<size_t>(GetWindowTextLengthW(window)) + 1);
        GetWindowTextW(window, text.data(), static_cast<int>(text.size()));
        copied = std::wstring(text.data()).substr(start, end - start);
        ++copyRequests;
        return 0;
    }
    return DefSubclassProc(window, message, wParam, lParam);
}

static void CheckFace(HFONT font, int weight) {
    const HDC dc = CreateCompatibleDC(nullptr);
    const auto old = SelectObject(dc, font);
    wchar_t face[80] {};
    TEXTMETRICW metrics {};
    GetTextFaceW(dc, ARRAYSIZE(face), face);
    GetTextMetricsW(dc, &metrics);
    Check(wcscmp(face, L"DComEasy Report Sans") == 0, "GDI selected the bundled face");
    Check(metrics.tmWeight == weight, "GDI selected the real regular/bold weight");
    SelectObject(dc, old);
    DeleteDC(dc);
}

static void Snapshot(HWND dialog, const wchar_t* path) {
    RECT area {};
    GetWindowRect(dialog, &area);
    area.right -= area.left;
    area.bottom -= area.top;
    const HDC dc = CreateCompatibleDC(nullptr);
    BITMAPINFO info {};
    info.bmiHeader.biSize = sizeof(BITMAPINFOHEADER);
    info.bmiHeader.biWidth = area.right;
    info.bmiHeader.biHeight = -area.bottom;
    info.bmiHeader.biPlanes = 1;
    info.bmiHeader.biBitCount = 32;
    void* pixels = nullptr;
    const HBITMAP bitmap = CreateDIBSection(dc, &info, DIB_RGB_COLORS, &pixels, nullptr, 0);
    const auto old = SelectObject(dc, bitmap);
    // WM_PRINT paints hidden dialog children relative to the whole window.
    // Include non-client dimensions so the title bar cannot crop the actions.
    SendMessageW(dialog, WM_PRINT, reinterpret_cast<WPARAM>(dc),
        PRF_NONCLIENT | PRF_CLIENT | PRF_CHILDREN | PRF_ERASEBKGND);
    BITMAPFILEHEADER fileHeader {};
    fileHeader.bfType = 0x4D42;
    fileHeader.bfOffBits = sizeof(fileHeader) + sizeof(info.bmiHeader);
    const DWORD pixelBytes = static_cast<DWORD>(area.right * area.bottom * 4);
    fileHeader.bfSize = fileHeader.bfOffBits + pixelBytes;
    FILE* output = nullptr;
    Check(_wfopen_s(&output, path, L"wb") == 0, "Open offscreen screenshot");
    if (output) {
        fwrite(&fileHeader, sizeof(fileHeader), 1, output);
        fwrite(&info.bmiHeader, sizeof(info.bmiHeader), 1, output);
        fwrite(pixels, pixelBytes, 1, output);
        fclose(output);
    }
    SelectObject(dc, old);
    DeleteObject(bitmap);
    DeleteDC(dc);
}

static void CheckDialog(const std::wstring& text, bool yesNo, const wchar_t* screenshot) {
    DialogState state { yesNo ? L"确认卸载 DComEasy" : L"卸载不完整", text.c_str(), yesNo };
    const EmptyTemplate definition;
    const HWND foreground = GetForegroundWindow();
    const HWND dialog = CreateDialogIndirectParamW(GetModuleHandleW(nullptr), &definition.dialog,
        nullptr, DialogProcedure, reinterpret_cast<LPARAM>(&state));
    Check(dialog != nullptr, "Create real dialog without making it visible");
    if (!dialog) return;
    Check(!IsWindowVisible(dialog), "Dialog remains hidden");
    Check(GetForegroundWindow() == foreground, "Desktop focus remains unchanged");
    CheckFace(state.bodyFont, 400);
    CheckFace(state.titleFont, 700);
    Check(LOWORD(SendMessageW(dialog, DM_GETDEFID, 0, 0)) == (yesNo ? IDNO : IDOK),
        "Default action is No or OK");
    Check((GetWindowLongPtrW(state.body, GWL_STYLE) & ES_READONLY) != 0, "Text cannot be edited");
    Check((GetWindowLongPtrW(GetDlgItem(dialog, yesNo ? IDNO : IDOK), GWL_STYLE) & BS_TYPEMASK) == BS_OWNERDRAW,
        "Dialog default retains themed rendering");
    std::vector<wchar_t> actual(text.size() + 1);
    GetWindowTextW(state.body, actual.data(), static_cast<int>(actual.size()));
    Check(text == actual.data(), "Full message survives without truncation");
    Check(SendMessageW(state.body, EM_GETLINECOUNT, 0, 0) > 1, "Chinese message wraps into multiple lines");
    RECT body {}, button {}, client {};
    GetWindowRect(state.body, &body);
    GetWindowRect(GetDlgItem(dialog, CopyAllId), &button);
    GetClientRect(dialog, &client);
    Check(body.bottom < button.top, "Long message never overlaps the actions");
    MapWindowPoints(HWND_DESKTOP, dialog, reinterpret_cast<POINT*>(&button), 2);
    Check(button.bottom < client.bottom, "Action buttons fit fully within the dialog client area");
    Check(client.bottom < GetSystemMetrics(SM_CYSCREEN), "Long message stays within the screen");
    if (text.size() > 4000) Check(body.bottom - body.top < SendMessageW(state.body, EM_GETLINECOUNT, 0, 0) * 12,
        "Long content remains scrollable within a bounded viewport");
    SetWindowSubclass(state.body, InterceptCopy, 77, 0);
    SendMessageW(state.body, EM_SETSEL, 0, 8);
    const HMENU menu = CopyMenu(state.body);
    Check(GetMenuItemCount(menu) == 2, "Context menu offers selected text and entire text");
    Check((GetMenuState(menu, CopySelectionId, MF_BYCOMMAND) & (MF_GRAYED | MF_DISABLED)) == 0,
        "Copy selection is available for selected text");
    Check((GetMenuState(menu, CopySelectionId, MF_BYCOMMAND) & MF_OWNERDRAW) != 0,
        "Context menu uses the bundled-font renderer");
    DestroyMenu(menu);
    SendMessageW(dialog, WM_COMMAND, CopySelectionId, 0);
    Check(copied == text.substr(0, 8), "Context command copies exactly the selection");
    SendMessageW(dialog, WM_COMMAND, CopyAllId, 0);
    Check(copied == text, "Copy All includes all long message content");
    DWORD start = 0, end = 0;
    SendMessageW(state.body, EM_GETSEL, reinterpret_cast<WPARAM>(&start), reinterpret_cast<LPARAM>(&end));
    Check(start == 0 && end == 8, "Copy All preserves the original selection");
    Check(copyRequests > 0, "Copy reaches native edit WM_COPY without touching the clipboard in tests");
    RemoveWindowSubclass(state.body, InterceptCopy, 77);
    SendMessageW(state.body, EM_SETSEL, 0, 0);
    const HMENU emptySelectionMenu = CopyMenu(state.body);
    Check((GetMenuState(emptySelectionMenu, CopySelectionId, MF_BYCOMMAND) & MF_GRAYED) != 0,
        "Copy selection is disabled when no text is selected");
    DestroyMenu(emptySelectionMenu);
    if (screenshot) Snapshot(dialog, screenshot);
    MSG enter {};
    enter.hwnd = dialog;
    enter.message = WM_KEYDOWN;
    enter.wParam = VK_RETURN;
    IsDialogMessageW(dialog, &enter);
    Check(state.result == (yesNo ? IDNO : IDOK), "Native dialog manager Enter uses the safe default");
    SendMessageW(dialog, WM_COMMAND, IDCANCEL, 0);
    Check(state.result == (yesNo ? IDNO : IDOK), "Escape chooses the safe result");
    SendMessageW(dialog, WM_CLOSE, 0, 0);
    Check(state.result == (yesNo ? IDNO : IDOK), "Close chooses the safe result");
    if (yesNo) {
        const HWND yes = GetDlgItem(dialog, IDYES);
        SendMessageW(yes, WM_KEYDOWN, VK_SPACE, 0);
        SendMessageW(yes, WM_KEYUP, VK_SPACE, 0);
        Check(state.result == IDYES, "Space on the native Yes button explicitly confirms");
        SendMessageW(dialog, WM_COMMAND, IDYES, 0);
        Check(state.result == IDYES, "Explicit Yes retains the original branch result");
        SendMessageW(dialog, WM_COMMAND, IDNO, 0);
        Check(state.result == IDNO, "Explicit No retains the original branch result");
    }
    DestroyWindow(dialog);
}

static void CheckEditableMenu() {
    const HWND edit = CreateWindowExW(WS_EX_NOACTIVATE, L"EDIT", L"E:\\DComEasy", ES_AUTOHSCROLL,
        0, 0, 400, 40, nullptr, nullptr, nullptr, nullptr);
    Check(edit != nullptr && !IsWindowVisible(edit), "Directory edit fixture stays hidden");
    Check(AttachEditMenu(edit) == 1 && AttachEditMenu(edit) == 1, "Install directory edit menu exactly once");
    DWORD_PTR reference = 0;
    Check(GetWindowSubclass(edit, EditableProcedure, 2, &reference) != FALSE, "Directory edit retains native behavior under subclass");
    if (reference) CheckFace(reinterpret_cast<DialogState*>(reference)->bodyFont, 400);
    SendMessageW(edit, EM_SETSEL, 3, -1);
    const HMENU menu = EditableMenu(edit);
    Check(GetMenuItemCount(menu) == 8, "Editable menu preserves Undo/Cut/Copy/Paste/Delete/Select All");
    Check((GetMenuState(menu, CopySelectionId, MF_BYCOMMAND) & MF_OWNERDRAW) != 0,
        "Directory edit menu uses the custom font renderer");
    DestroyMenu(menu);
    EditCommand(edit, DeleteId);
    wchar_t text[80] {};
    GetWindowTextW(edit, text, ARRAYSIZE(text));
    Check(wcscmp(text, L"E:\\") == 0, "Delete removes only selected path text");
    Check(SendMessageW(edit, EM_CANUNDO, 0, 0) != FALSE, "Deleting path text remains undoable");
    EditCommand(edit, UndoId);
    GetWindowTextW(edit, text, ARRAYSIZE(text));
    Check(wcscmp(text, L"E:\\DComEasy") == 0, "Undo restores the exact directory path");
    SetWindowSubclass(edit, InterceptCopy, 77, 0);
    EditCommand(edit, SelectAllId);
    EditCommand(edit, CopySelectionId);
    Check(copied == L"E:\\DComEasy", "Directory menu Copy returns the full selected path");
    RemoveWindowSubclass(edit, InterceptCopy, 77);
    DestroyWindow(edit);
}

int wmain(int argc, wchar_t** argv) {
    SetErrorMode(SEM_FAILCRITICALERRORS | SEM_NOGPFAULTERRORBOX | SEM_NOOPENFILEERRORBOX);
    SetProcessDPIAware();
    if (argc != 2) return 2;
    const std::wstring regular = std::wstring(argv[1]) + L"\\ReportSans.ttf";
    const std::wstring bold = std::wstring(argv[1]) + L"\\ReportSans-Bold.ttf";
    Check(AddFontResourceExW(regular.c_str(), FR_PRIVATE, nullptr) > 0, "Load bundled regular font");
    Check(AddFontResourceExW(bold.c_str(), FR_PRIVATE, nullptr) > 0, "Load bundled bold font");
    CheckDialog(L"DComEasy 已安装在：E:\\软件\\DComEasy\r\n是否卸载？选择“否”将退出，不会重新安装。", true,
        L"confirmation.bmp");
    CheckDialog(L"DComEasy 卸载不完整：文件、所选用户数据、凭据、快捷方式或注册信息清理失败。部分内容可能已删除，卸载登记已尽量保留，请检查卸载明细后重试。", false,
        L"error.bmp");
    std::wstring longMessage;
    for (int i = 0; i < 150; ++i) longMessage += L"很长的中文诊断文本、目录与错误说明。完整信息必须可选择和复制。\r\n";
    CheckDialog(longMessage, false, nullptr);
    CheckEditableMenu();
    RemoveFontResourceExW(regular.c_str(), FR_PRIVATE, nullptr);
    RemoveFontResourceExW(bold.c_str(), FR_PRIVATE, nullptr);
    std::printf("Installer dialog hidden-window tests: %d failure(s).\n", failures);
    return failures ? 1 : 0;
}
