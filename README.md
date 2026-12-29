# scanconstract
scan constractand control with ai


Checks a folder of scanned Persian employment contracts, offline, in its own Windows app window (Blazor Hybrid, one exe): national ID against the file name, contract period (hire date for new staff), employee signature, and who on the active-staff Excel has not signed. Results go to `contracts.db` (SQLite) beside the exe and a highlighted Excel file.

- Usage and rules (Persian): [README.txt](README.txt)
- Test: `ContractCheck.exe --selftest > result.txt`
- Windows build: `dotnet publish -c Release -o out`

Needs the .NET 10 SDK; the build also works on Linux. Never commit contracts or staff lists.
