--[[
	Lightweight OBS Notifier trigger script.

	Listens for OBS frontend events (replay buffer saved and screenshot taken)
	and launches the standalone OBSNotifier.Lite.exe to display the default
	Nvidia-like notification. Nothing runs in the background.

	Requires OBS Studio 29+ (obs_frontend_get_last_replay / get_last_screenshot).
--]]

obs = obslua

local ffi = require("ffi")
local bit = require("bit")

local CREATE_NO_WINDOW = 0x08000000
local CREATE_NEW_PROCESS_GROUP = 0x00000200

ffi.cdef [[
typedef void* HANDLE;

typedef struct _STARTUPINFOW {
	uint32_t cb;
	void* lpReserved;
	void* lpDesktop;
	void* lpTitle;
	uint32_t dwX;
	uint32_t dwY;
	uint32_t dwXSize;
	uint32_t dwYSize;
	uint32_t dwXCountChars;
	uint32_t dwYCountChars;
	uint32_t dwFillAttribute;
	uint32_t dwFlags;
	uint16_t wShowWindow;
	uint16_t cbReserved2;
	void* lpReserved2;
	HANDLE hStdInput;
	HANDLE hStdOutput;
	HANDLE hStdError;
} STARTUPINFOW, *LPSTARTUPINFOW;

typedef struct _PROCESS_INFORMATION {
	HANDLE hProcess;
	HANDLE hThread;
	uint32_t dwProcessId;
	uint32_t dwThreadId;
} PROCESS_INFORMATION, *LPPROCESS_INFORMATION;

int MultiByteToWideChar(
	unsigned int CodePage,
	unsigned int dwFlags,
	const char* lpMultiByteStr,
	int cbMultiByte,
	wchar_t* lpWideCharStr,
	int cchWideChar);

int CreateProcessW(
	const wchar_t* lpApplicationName,
	wchar_t* lpCommandLine,
	void* lpProcessAttributes,
	void* lpThreadAttributes,
	int bInheritHandles,
	uint32_t dwCreationFlags,
	void* lpEnvironment,
	const wchar_t* lpCurrentDirectory,
	LPSTARTUPINFOW lpStartupInfo,
	LPPROCESS_INFORMATION lpProcessInformation);

int CloseHandle(HANDLE hObject);
]]

local current_settings = nil
local exe_path = nil

local function quote_arg(arg)
	arg = tostring(arg)
	arg = arg:gsub('(\\*)"', '%1%1\\"')
	arg = arg:gsub('(\\+)$', function(bs) return bs .. bs end)
	return '"' .. arg .. '"'
end

local function execute(commandLine)
	local len = ffi.C.MultiByteToWideChar(65001, 0, commandLine, #commandLine, nil, 0)
	if len <= 0 then
		return false
	end

	local wide = ffi.new("wchar_t[?]", len + 1)
	ffi.C.MultiByteToWideChar(65001, 0, commandLine, #commandLine, wide, len)

	local si = ffi.new("STARTUPINFOW")
	si.cb = ffi.sizeof(si)
	local pi = ffi.new("PROCESS_INFORMATION")

	local flags = bit.bor(CREATE_NO_WINDOW, CREATE_NEW_PROCESS_GROUP)
	local ok = ffi.C.CreateProcessW(nil, wide, nil, nil, 0, flags, nil, nil, si, pi) ~= 0
	if ok then
		ffi.C.CloseHandle(pi.hProcess)
		ffi.C.CloseHandle(pi.hThread)
	end
	return ok
end

local function get_exe_path()
	if not current_settings then
		return nil
	end

	local path = obs.obs_data_get_string(current_settings, "exe_path")
	if path and path ~= "" then
		return path
	end

	if script_path then
		local sp = script_path()
		if sp then
			local dir = sp:match("^(.*)[/\\]")
			if dir then
				local candidate = dir .. "\\OBSNotifier.Lite.exe"
				local f = io.open(candidate, "rb")
				if f then
					f:close()
					return candidate
				end
			end
		end
	end

	return nil
end

local function show_notification(kind, title, file_path)
	if not exe_path then
		obs.script_log(obs.LOG_WARNING, "OBSNotifier.Lite: executable path is not set in the script properties.")
		return
	end

	if not file_path or file_path == "" then
		obs.script_log(obs.LOG_WARNING, "OBSNotifier.Lite: could not determine the saved file path for " .. title .. ".")
		return
	end

	local cmd = quote_arg(exe_path)
		.. " --type " .. kind
		.. " --title " .. quote_arg(title)
		.. " --path " .. quote_arg(file_path)

	if not execute(cmd) then
		obs.script_log(obs.LOG_WARNING, "OBSNotifier.Lite: failed to launch: " .. cmd)
	end
end

local function handle_replay_saved()
	obs.timer_remove(handle_replay_saved)

	local path = obs.obs_frontend_get_last_replay()
	show_notification("ReplaySaved", "Replay saved", path)
end

local function handle_screenshot_taken()
	obs.timer_remove(handle_screenshot_taken)

	local path = obs.obs_frontend_get_last_screenshot()
	show_notification("ScreenshotSaved", "Screenshot saved", path)
end

local function on_frontend_event(event)
	if obs.OBS_FRONTEND_EVENT_REPLAY_BUFFER_SAVED and event == obs.OBS_FRONTEND_EVENT_REPLAY_BUFFER_SAVED then
		if obs.obs_frontend_get_last_replay then
			obs.timer_add(handle_replay_saved, 200)
		else
			obs.script_log(obs.LOG_WARNING, "OBSNotifier.Lite: OBS 29+ is required to get the saved replay path.")
		end
	elseif obs.OBS_FRONTEND_EVENT_SCREENSHOT_TAKEN and event == obs.OBS_FRONTEND_EVENT_SCREENSHOT_TAKEN then
		if obs.obs_frontend_get_last_screenshot then
			obs.timer_add(handle_screenshot_taken, 200)
		else
			obs.script_log(obs.LOG_WARNING, "OBSNotifier.Lite: OBS 29+ is required to get the saved screenshot path.")
		end
	end
end

function script_description()
	return [[Displays OBS Notifier notifications (Nvidia-like style) for saved replay buffers and screenshots.

Requires OBS Studio 29 or newer and the standalone OBSNotifier.Lite.exe.]]
end

function script_properties()
	local properties = obs.obs_properties_create()
	obs.obs_properties_add_path(properties, "exe_path", "Notifier executable", obs.OBS_PATH_FILE, "Executable (*.exe)", nil)
	return properties
end

function script_update(settings)
	current_settings = settings
	exe_path = get_exe_path()
end

function script_load(settings)
	current_settings = settings
	exe_path = get_exe_path()
	obs.obs_frontend_add_event_callback(on_frontend_event)
end

function script_unload()
	obs.timer_remove(handle_replay_saved)
	obs.timer_remove(handle_screenshot_taken)
	obs.obs_frontend_remove_event_callback(on_frontend_event)
end
