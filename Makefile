# Build helpers for OBS Notifier.
#
# Works from WSL (uses Windows MSBuild via interop, paths converted with
# wslpath) and from Windows shells with MSBuild on PATH (Developer Command
# Prompt / PowerShell / Git Bash).
#
# Usage:
#   make                 # build only the standalone OBSNotifier.Lite.exe (Release)
#   make app             # restore NuGet packages and build the full solution
#   make notifier        # build only OBSNotifier.Lite.exe
#   make CONFIG=Debug notifier
#   make clean
#   make dist            # copy exe + lua script into dist/OBSNotifier.Lite/
#   make install         # copy exe + lua script to C:\bin\playnite-obs
#
# Requirements on Windows: MSBuild (VS 2022 or Build Tools) and the
# .NET Framework 4.7.2 targeting pack.

CONFIG   ?= Release
PLATFORM ?= Any CPU

SOLUTION      := OBSNotifier.sln
NOTIFIER_PROJ := OBSNotifier.Lite/Notifier/OBSNotifier.Lite.csproj
LUA_SCRIPT    := OBSNotifier.Lite/obs_notifier.lua
NOTIFIER_EXE  := OBSNotifier.Lite/Notifier/bin/$(CONFIG)/OBSNotifier.Lite.exe
DIST_DIR      := dist/OBSNotifier.Lite

IS_WSL := $(shell uname -r 2>/dev/null | grep -qi microsoft && echo 1)

ifeq ($(IS_WSL),1)
  INSTALL_DIR ?= /mnt/c/bin/playnite-obs
else
  INSTALL_DIR ?= C:/bin/playnite-obs
endif

ifeq ($(IS_WSL),1)
  # Locate MSBuild on the Windows side via vswhere.
  VSWHERE := /mnt/c/Program Files (x86)/Microsoft Visual Studio/Installer/vswhere.exe
  ifeq ($(origin MSBUILD), undefined)
    VS_INSTALL := $(shell "$(VSWHERE)" -latest -products '*' -requires Microsoft.Component.MSBuild -property installationPath 2>/dev/null | tr -d '\r')
    ifneq ($(strip $(VS_INSTALL)),)
      MSBUILD := $(shell wslpath -u "$(VS_INSTALL)/MSBuild/Current/Bin/MSBuild.exe")
    else
      MSBUILD := msbuild.exe
    endif
  endif
  ifeq ($(origin NUGET), undefined)
    NUGET := $(shell command -v nuget 2>/dev/null || command -v nuget.exe 2>/dev/null || echo nuget)
  endif
  # Convert WSL paths to Windows paths for MSBuild.
  winpath = $(shell wslpath -w "$(abspath $(1))")
else
  MSBUILD ?= msbuild
  NUGET   ?= nuget
  winpath = $(1)
endif

ifneq ($(strip $(MSBUILD)),)
  MSBUILD_BIN := "$(MSBUILD)"
else
  MSBUILD_BIN := msbuild
endif

MSBUILD_COMMON := /p:Configuration=$(CONFIG) /m /nologo

# Optional override if the .NET Framework 4.7.2 targeting pack is not installed.
# E.g. extracted Microsoft.NETFramework.ReferenceAssemblies.net472 package:
#   make notifier REF_ASSEMBLIES=/path/to/build/.NETFramework/v4.7.2
ifdef REF_ASSEMBLIES
  MSBUILD_COMMON += '/p:FrameworkPathOverride=$(call winpath,$(REF_ASSEMBLIES))'
endif

.PHONY: all notifier solution app restore clean dist install

all: notifier

# Note: the project files use the "AnyCPU" platform (no space); the solution
# maps its "Any CPU" configuration to it.
notifier:
	"$(MSBUILD)" '$(call winpath,$(NOTIFIER_PROJ))' $(MSBUILD_COMMON)

restore:
	"$(NUGET)" restore '$(call winpath,$(SOLUTION))'

solution: restore
	"$(MSBUILD)" '$(call winpath,$(SOLUTION))' $(MSBUILD_COMMON) /p:Platform="$(PLATFORM)"

# Full original application + notifier (solution includes both projects).
app: solution

clean:
	"$(MSBUILD)" '$(call winpath,$(NOTIFIER_PROJ))' /t:Clean $(MSBUILD_COMMON)
	"$(MSBUILD)" '$(call winpath,$(SOLUTION))' /t:Clean $(MSBUILD_COMMON) /p:Platform="$(PLATFORM)"

dist: notifier
	mkdir -p "$(DIST_DIR)"
	cp "$(NOTIFIER_EXE)" "$(DIST_DIR)/OBSNotifier.Lite.exe"
	cp "$(LUA_SCRIPT)" "$(DIST_DIR)/obs_notifier.lua"
	@echo "Copied OBSNotifier.Lite.exe and obs_notifier.lua to $(DIST_DIR)/"

install: notifier
	mkdir -p "$(INSTALL_DIR)"
	cp "$(NOTIFIER_EXE)" "$(INSTALL_DIR)/OBSNotifier.Lite.exe"
	cp "$(LUA_SCRIPT)" "$(INSTALL_DIR)/obs_notifier.lua"
	@echo "Installed OBSNotifier.Lite.exe and obs_notifier.lua to $(INSTALL_DIR)/"
