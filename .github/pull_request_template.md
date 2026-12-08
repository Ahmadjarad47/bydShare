## Summary

<!-- What does this change and why? Link related issues (Fixes #123). -->

## Type of change

- [ ] Bug fix
- [ ] New feature
- [ ] Refactor / cleanup
- [ ] Documentation
- [ ] CI / build

## Checklist

- [ ] `dotnet test BydShare.sln` passes
- [ ] `cd web && npx ng test --watch=false && npx ng build` passes (if the web app changed)
- [ ] Both Android apps build in Debug without new warnings (if Android code changed)
- [ ] New logic is covered by tests (pure logic in `BydShare.Core` / `web/src/app/core`)
- [ ] Protocol changes are made on **both** sides (C# and TypeScript) and in the shared test vectors
- [ ] Docs / CHANGELOG updated if behaviour changed
- [ ] No secrets, keystores or personal data added

## Testing

<!-- How did you test? Which phone / Android version / car screen or browser? Say honestly if it was not tested on a real device. -->
