# Dependency policy

- Prefer maintained packages with active releases and a clear support policy.
- Check package maintenance, security advisories, license, and Node.js compatibility before adding a dependency.
- Avoid deprecated or unsupported packages. Prefer Node.js standard APIs where they provide equivalent behavior.
- Keep direct and transitive dependencies in `package.json` and `package-lock.json` synchronized.
- Run `npm ci`, `npm audit`, `npm outdated`, typecheck, tests, and the production build after dependency changes.
- Do not use `npm audit fix --force` or major upgrades as an automatic fix.
- Overrides are allowed only for a documented, tested security patch with compatible APIs.
- Document unavoidable exceptions here, including the package, reason, risk, and review date.
