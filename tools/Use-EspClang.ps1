# ESP-IDF bindgen loads libclang and its neighboring DLL dependencies on Windows.
$ErrorActionPreference = 'Stop'
if ($env:LIBCLANG_PATH) {
	$clang = $env:LIBCLANG_PATH
	if (Test-Path -LiteralPath $clang -PathType Leaf) {
		$clang = Split-Path -Parent $clang
	}
} else {
	$sysroot = (& rustc '+esp' --print sysroot).Trim()
	if ($LASTEXITCODE -ne 0) { throw 'Could not locate the ESP Rust toolchain.' }
	$clang = Join-Path $sysroot 'xtensa-esp32-elf-clang/esp-clang/bin'
}

if (!(Test-Path -LiteralPath (Join-Path $clang 'libclang.dll'))) {
	throw "ESP libclang.dll not found in $clang."
}
$env:LIBCLANG_PATH = $clang
if (($env:PATH -split [IO.Path]::PathSeparator) -notcontains $clang) {
	$env:PATH = "$clang$([IO.Path]::PathSeparator)$env:PATH"
}
