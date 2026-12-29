# scanconstract
scan constractand control with ai


Checks a folder of scanned Persian employment contracts, offline on Windows: national ID against the file name, contract period (hire date for new staff), employee signature, and who on the active-staff Excel has not signed. Results go to SQLite and a highlighted Excel file.

- Usage and rules (Persian): [README.txt](README.txt)
- Test: `dotnet run -- --selftest`
- Windows build: `dotnet publish -c Release -r win-x64 --self-contained -o out`

Needs the .NET 10 SDK. Never commit contracts or staff lists.
