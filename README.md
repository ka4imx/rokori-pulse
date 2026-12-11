# Rokori Pulse (core build, v0.1)
Unofficial, independent username-availability checker for Rokori. Passing validation does not guarantee registration.

## Get the EXE
Push this folder to a GitHub repo → Actions tab → "build-exe" → download the `RokoriPulse` artifact.
Or locally on Windows with the .NET 8 SDK: `dotnet publish -c Release -o out`.
The result is a self-contained single-file EXE: no .NET install, no admin rights, no console.

History is appended to `%LOCALAPPDATA%\RokoriPulse\history.csv`.
