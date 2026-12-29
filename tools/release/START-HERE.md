# OpenBRUTAL Playground

Extract the entire archive into a writable folder. Open a terminal there and run `dotnet --list-runtimes`. Look for `Microsoft.NETCore.App 10.`. Install the [.NET 10 Runtime](https://dotnet.microsoft.com/download/dotnet/10.0) if it is missing.

## Try three examples

```sh
dotnet OpenBrutal.Playground.dll --script samples/scripts/health.obr 100 40 0.25
dotnet OpenBrutal.Playground.dll --inspect samples/scripts/docking.obr 14 6 docking.html 6
dotnet OpenBrutal.Playground.dll --texture samples/scripts/sundown.obr lake.png
```

Expect `70` in the terminal. Open `docking.html` in a browser to explore the recorded steps and `lake.png` in an image viewer. Change the armor argument to `0.5` and run the first command again for `80`.

## Keep exploring

Run `dotnet OpenBrutal.Playground.dll --passages samples/scripts/passages.obr 3` to plot a sheltered route. Compare with risk `0`.

The [sample catalog](https://github.com/theworker02/OpenBRUTAL/blob/main/samples/README.md) lists all scripts. In the [full guide](https://github.com/theworker02/OpenBRUTAL/tree/main#readme), replace `dotnet run --project samples/OpenBrutal.Playground -c Release --no-build --` with `dotnet OpenBrutal.Playground.dll`. Keep the flag that follows it.

Keep the DLLs, JSON files and samples directory together. The managed examples above need no GPU. See the guide for native dependencies before trying windowed, font or Vulkan examples.
