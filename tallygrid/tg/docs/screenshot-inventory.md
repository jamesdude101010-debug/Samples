# Reference screenshot inventory

57 Google Sheets reference screenshots. They are not included in this repository.
Tallygrid's own screenshots are in `docs/screens/`.

Status words are those of `checklist.md`. Verified means a browser test exercises it (`e2e/`). Status describes the function, not pixel similarity.

| File | Area | Component | Interaction | Expected | Tallygrid status |
|---|---|---|---|---|---|
| alignment2_button.png | Editor | Toolbar | Vertical align drop-down | Top, middle, bottom | Implemented |
| alignmnet_button.png | Editor | Toolbar | Horizontal align drop-down | Left, centre, right | Implemented |
| data_create_group_by_view.png | Data menu | Submenu | Create group by view | Grouped table view | Not started |
| data_data_cleanup.png | Data menu | Submenu | Data clean-up | Suggestions, remove duplicates, trim | Verified: duplicates and trim; no suggestions |
| data_menu.png | Data menu | Menu | Open Data | Sort, filter, protect, names, validation, split | Verified for those; analyse, group-by, filter views, slicer, named functions, randomise, column stats, extraction, connectors not started |
| data_sort_sheet.png | Data menu | Submenu | Sort sheet | A-Z and Z-A by column | Verified |
| edit_delete.png | Edit menu | Submenu | Delete | Values, row, column, notes, shift cells | Verified: rows, columns, shift up/left; Implemented: values, notes |
| edit_menu.png | Edit menu | Menu | Open Edit | Undo, redo, clipboard, move, delete, find | Verified, including Move rows/columns (no drag to move) |
| edit_paste_special.png | Edit menu | Submenu | Paste special | Values, format, formula, transposed, others | Verified: values, transposed; Implemented: format, formula; Not started: conditional format only, validation only, column width, all except borders |
| extension_menu.png | Extensions | Menu | Add-ons, macros, Apps Script | Scripting platform | Not started (no menu shown) |
| file_download.png | File menu | Submenu | Download | xlsx, ods, pdf, html, csv, tsv | Verified: xlsx, html, csv, tsv; Implemented: PDF through the print dialog; Not started: ods |
| file_import_upload.png | File | Import dialog | Upload tab | Choose or drop a file | Verified: choose a file |
| file_import_upload_progress.png | File | Import dialog | Upload progress | Progress and cancel | Implemented: progress bar |
| file_menu.png | File menu | Menu | Open File | New, open, import, copy, share, download, rename, bin, history, details, settings, print | Verified: import, copy, download, history, settings, print; Not started: email, move to folder, shortcut, offline toggle, security limitations |
| file_new.png | File menu | Submenu | New | Spreadsheet, table, template | Implemented: spreadsheet; Not started: templates |
| file_open_upload.png | File | Open dialog | Upload tab | Open a local file | Partly: Open goes to the home list; use Import for local files |
| file_open_upload_progress.png | File | Open dialog | Uploading | Progress | Implemented via Import |
| file_open_upload_progress_upload_file.png | File | Import options | Location and separator | Choose how to import | Verified |
| file_open_upload_progress_upload_file_import_location.png | File | Import options | Import location list | New, insert, replace, append, at cell | Implemented; browser-tested: new sheet only |
| file_open_upload_progress_upload_file_seperator__type.png | File | Import options | Separator list | Auto, tab, comma, custom | Implemented; browser-tested: auto |
| file_setting_calculation.png | File | Settings | Calculation tab | Mode, recalculation, iterative | Not started |
| file_settting_general.png | File | Settings | General tab | Locale, time zone | Verified: locale; Implemented: currency; Not started: time zone, display language |
| file_version_history.png | File menu | Submenu | Version history | Name version, open history | Verified |
| filter_applied.png | Filter | Column drop-down | Open filtered header | Sort, filter by colour, condition, values | Verified |
| filter_by_color.png | Filter | Submenu | Filter by colour | Fill and text colour | Implemented |
| filter_by_condition1.png | Filter | Condition list | Choose condition | Text, date, number conditions | Verified: greater than; other conditions Implemented |
| filter_by_condition2.png | Filter | Condition list | Lower part of list | Data validated, custom formula | Not started in filters |
| format_conditional_formating.png | Format | Side panel | Single colour rule | Range, condition, style | Verified |
| format_conditional_formating_colorscale.png | Format | Side panel | Shows alternating colours and font size list | Banding presets, header, footer; sizes | Verified: banding, font size; Not started: footer, preset gallery parity |
| format_conditional_formating_formating_rules.png | Format | Condition list | Rule conditions | Same conditions as filter, custom formula | Verified: greater than; others Implemented |
| format_menu.png | Format menu | Menu | Open Format | Number, text, alignment, wrap, rotate, size, merge, rules | Verified; Not started: theme, smart chips, convert to table |
| format_numbers.png | Format menu | Submenu | Number formats | Automatic to custom formats | Verified: number, currency; Implemented: other presets; Not started: custom formats |
| format_rotation.png | Format menu | Submenu | Rotation | Tilt, stack, rotate, custom angle | Implemented |
| format_text.png | Format menu | Submenu | Text | Bold, italic, underline, strike | Verified: bold, italic |
| format_wrapping.png | Format menu | Submenu | Wrapping | Overflow, wrap, clip | Verified: wrap |
| group_by__button.png | Editor | Toolbar | Group-by drop-down | Group-by and filter views | Not started |
| help_menu.png | Help menu | Menu | Open Help | Search, function list, shortcuts, online help | Verified: menu search; Implemented: function list, shortcuts; no online pages (offline product) |
| home.png | Home | Document list | Home screen | Templates, search, owner filter, date groups, grid/list | Implemented; Not started: template gallery, folders |
| insert_cells.png | Insert menu | Submenu | Insert cells | Shift right or down | Verified: shift right and down |
| insert_columns.png | Insert menu | Submenu | Insert columns | Left or right | Verified |
| insert_functions.png | Insert menu | Submenu | Function | Function categories | Implemented (about 170 functions; no engineering, database or web categories) |
| insert_menu.png | Insert menu | Menu | Open Insert | Cells, rows, chart, pivot, image, drawing, function, link, tick box, drop-down, emoji, comment, note | Verified: rows, columns, sheet, chart, link, tick box, drop-down, comment, note; Not started: pivot, image, drawing, emoji, smart chips, tables |
| insert_rows.png | Insert menu | Submenu | Insert rows | Above or below | Verified |
| main_sheet.png | Editor | Grid and chrome | Blank sheet | Title, menus, toolbar, formula bar, grid, tabs | Verified, including paint format |
| rotation_button.png | Editor | Toolbar | Rotation drop-down | Quick rotation | Implemented |
| sort_by_color.png | Filter | Submenu | Sort by colour | Sort on fill or text colour | Not started |
| tools_calculations_controls.png | Tools menu | Submenu | Calculation controls | Automatic or manual | Not started |
| tools_menu.png | Tools menu | Menu | Open Tools | Form, spelling, suggestions, calculation, notifications, accessibility | Not started (no menu shown) |
| tools_spellings.png | Tools menu | Submenu | Spelling | Spell check, dictionary | Not started |
| version__history.png | Version history | Full view | Preview with highlighted changes | Version list, preview, highlight, restore | Verified: list, preview, restore; Implemented: highlight changes, named only |
| view_comments.png | View menu | Submenu | Comments | Hide, minimise, show all | Implemented |
| view_feeze.png | View menu | Submenu | Freeze | Rows and columns | Verified: 1 row; Implemented: other choices |
| view_group.png | View menu | Submenu | Group | Group and ungroup rows | Not started |
| view_menu.png | View menu | Menu | Open View | Show, freeze, group, comments, hidden sheets, zoom, full screen | Verified except group (not started); full screen Implemented |
| view_show.png | View menu | Submenu | Show | Formula bar, gridlines, formulae, protected ranges | Verified except protected ranges (Implemented) |
| view_zoom.png | View menu | Submenu | Zoom | 50 to 200 percent | Verified |
| wrap_button.png | Editor | Toolbar | Wrap drop-down | Overflow, wrap, clip | Implemented |

## Review of 24 December 2026
All 57 images were viewed, as reduced tiles. Three outdated rows above were corrected from the code and tests.
Visual spacing and typography were not compared side by side with the running application.

Suggested order for the remaining gaps, by everyday usefulness:
1. Custom number, date and currency formats (format_numbers.png).
2. Sort by colour (sort_by_color.png), and data-validation and custom-formula filter conditions (filter_by_condition2.png).
3. Remaining paste-special choices (edit_paste_special.png), time zone (file_settting_general.png), row and column grouping (view_group.png).
4. Lower: filter and group-by views, slicers, named functions, pivot tables, images, templates, ODS, calculation settings, spelling, extensions.
