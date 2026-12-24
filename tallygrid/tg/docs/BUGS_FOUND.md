# Tallygrid Bugs Found

Date: 24 December 2026

## Fixed

### Custom decimal buttons did not change custom formats

- Severity: Medium
- Reproduction: Apply a custom pattern such as `#,##0.00`, then use Increase or Decrease decimal places.
- Previous behavior: The selected cells retained the original custom pattern because custom formatting is handled before the generic decimal setting.
- Root cause: `decimals()` updated only the generic `decimals` style property and did not rewrite custom patterns.
- Fix: Added `setCustomDecimals()` and changed the editor to rewrite all custom-format sections to the requested decimal count.
- Regression test: Added `setCustomDecimals()` unit coverage.
- Browser verification: Custom pattern application, increase, decrease and reload persistence passed.
- Status: FIXED
