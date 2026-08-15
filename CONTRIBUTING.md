# Contributing

Thanks for helping make Windowfull better.

1. Create a focused branch from `main`.
2. Keep the extension free of page injection, host permissions, telemetry, and browsing-data collection.
3. Run `npm run lint`, `npm test`, and `dotnet run --project tests/Windowfull.Native.Tests -c Release`.
4. Describe the user-facing behavior and Windows/browser versions tested in the pull request.

Native window changes must always be reversible. Any failure after the browser creates a popup should restore the original window style and return the tab to a normal browser window.
