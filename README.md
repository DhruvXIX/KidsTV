# Kids TV (Windows)

## Run
1. Install the .NET 10 SDK.
2. In this folder: `dotnet run` (the first build downloads VLC, so it needs internet once).

## Make a copy that runs offline on any Windows PC
`dotnet publish -c Release -r win-x64 --self-contained -o publish`
Copy the whole `publish` folder and run KidsTV.exe.

## Use
Default PIN is 1234; change it. Press P for the TV guide.
A new show starts from its first episode on the day you add it and moves on each air day.

## Limits
This is not a full child lock: the Windows key and Ctrl+Alt+Del still work. Use a separate child Windows account.
