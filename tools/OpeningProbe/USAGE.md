# Operações Especiais opening checks

The opening check traces the front end, the prologue transition and the first desert map. It reads streaming references and Kismet output links before comparing them with a player recording.

## Build and run the synthetic tests

Use the .NET 9 SDK and a sibling checkout of [Demake Harness](https://github.com/Engrenagens-do-Passado/demake-harness). Run the commands from the game project's root in PowerShell. Set `$work` to a fresh private directory outside both repositories. In Sweet Storage environments, use the absolute path returned by your lease. The tests do not need a game installation.

~~~powershell
$project = (Get-Location).Path
$env:TEMP = $env:TMP = $env:TMPDIR = $work
$env:DOTNET_PROCESSOR_COUNT = '1'
dotnet build "tools/OpeningProbe/OpeningProbe.csproj" -c Release -m:1 --disable-build-servers --artifacts-path "$work/sdk"
$tool = "$work/sdk/bin/OpeningProbe/release/OpeningProbe.dll"
dotnet $tool self-test "$work/synthetic"
~~~

For a different checkout layout, add `"-p:Ue3HarnessRoot=$harnessRoot"` to the build and use that checkout's CLI project below. The project references the shared C# library in `helengine.demake.unreal3`.

## Check a local installation

~~~powershell
dotnet build ../demake-harness/src/Ue3Harness/Ue3Harness.csproj -c Release -m:1 --disable-build-servers --artifacts-path "$work/shared"
$harness = "$work/shared/bin/Ue3Harness/release/ue3-harness.dll"
dotnet $harness steam --app 50300
~~~

Set `$installation` to the absolute installation directory from the manifest. Check that the download is complete. Use a new output path for every run. A table scan with exit code 2 has gaps. Review the inventory before running the game-specific checks.

~~~powershell
dotnet $harness acervo --modo tabelas --raiz $project --alvos "$project/settings/source.json" --destino "$work/tables"
$inventory = "$work/tables/spec-ops.files.jsonl"
$profile = "$project/settings/spec-ops-opening.json"
dotnet $tool inventory --root $installation --inventory $inventory --profile $profile --output "$work/candidates.json"
dotnet $tool package --root $installation --inventory $inventory --profile $profile --file 'SRGame/CookedPCConsole/SP_Desert01_p.upk' --property-start 4 --connections true --output "$work/desert.json"
dotnet $tool summary "$work/desert.json"
~~~

## Reading the results

The profile selects possible entry, front-end and prologue packages. Override its name filter with `--match REGEX`. The inventory pass verifies sizes and prefix hashes. The package pass checks the full source hash when available and detects changes during the read. It rejects redirected paths and paths outside the selected installation.

The result includes package and expanded hashes, export IDs, class, path, bounds, import roots and per-object failures. The property offset is relative to the export. An offset that works for one object may fail on a different class. The optional connection pass calls the shared `SequenceConnectionReader` for verified OutputLinks layouts. It retains pin indices, nested links, nullable fields and scalar conditions. Other native arrays and structs remain opaque.

The desert package is an example. A streaming reference shows a possible dependency. A wire shows a possible connection. Neither establishes loading order, runtime residency or activation. An export with “Sequence” in its name may belong to an animation or behavior tree.

Exit code 0 indicates a successful query or summary, 1 invalid input or validation failure, 2 incomplete evidence or candidate read failures, and 3 no matches. Inspect per-object errors before interpreting the totals.

Keep personal reports, game files, inputs, recordings and build artifacts out of Git.
