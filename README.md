# FanWidget

A small Windows widget that answers one question: **why is my fan running so hard, and is that normal?**

<img src="docs/demo.gif" width="460" alt="A spinning fan drops from the top of the screen and explains which program is loading the CPU">

When the CPU stays busy, a fan drops from the top edge of the screen, names the program behind the load, and says whether it is expected. Then it folds back into a small arrow. The interface is in English and Hebrew: it follows the Windows display language, and you can switch in the menu.

[עברית](#עברית)

## What it tells you

| Colour | Meaning |
|---|---|
| Green | Expected. A known program with a verified signature, such as an antivirus scan. |
| Orange | Worth a look. An unknown program, or a tool that runs other code, such as Python. |
| Red | Suspicious. A tampered file, a program posing as a Windows component, or known unwanted software. |

## Install

Download `FanWidget-Setup.exe` from the Releases page and run it. It installs for the current user and does not need administrator rights. The installer is not code-signed, so Windows SmartScreen may show a warning.

Right-click the arrow for the menu: a 30-second load test, pause, alert sensitivity, language, start with Windows, and exit.

## Build

You need 64-bit Windows with .NET Framework 4.x. There is nothing else to install.

```
build.cmd
```

This runs the tests and creates `build\FanWidget.exe`. If [NSIS](https://nsis.sourceforge.io) is on your PATH, it also creates the installer.

## How it works

- **Load:** `GetSystemTimes` for the total and `NtQuerySystemInformation` for each process, so protected processes are measured without administrator rights.
- **Verdict:** `WinVerifyTrust` and the Windows catalogs check the signature. Rules in [`Judge.cs`](src/Judge.cs) combine the signature, the file location and the program name.
- **Antivirus:** found through Windows Security Center, so it is not tied to one product.
- **Drawing:** GDI+ into a per-pixel transparent layered window.

## Limits

- It does not read the fan speed. Windows has no standard way to get it, so the widget infers it from CPU load, and shows the temperature when Windows reports one.
- It is not an antivirus. Green means known and expected, not scanned and clean.
- `NtQuerySystemInformation` is only partly documented by Microsoft and could change.

It makes no network connections of its own, and it never closes other programs.

## עברית

וידג'ט קטן ל-Windows שעונה על שאלה אחת: **למה המאוורר עובד חזק, והאם זה תקין?**

כשהמעבד עמוס לאורך זמן, מאוורר יורד מראש המסך, מראה איזו תוכנה מעמיסה ואם העומס צפוי, ואז מתקפל בחזרה לחץ קטן.

- **ירוק:** צפוי. תוכנה מוכרת עם חתימה מאומתת.
- **כתום:** כדאי לשים לב. תוכנה לא מוכרת, או כלי שמריץ קוד אחר.
- **אדום:** חשוד. קובץ ששונה, התחזות לרכיב Windows, או תוכנה לא רצויה.

**התקנה:** הורידו את `FanWidget-Setup.exe` מעמוד ה-Releases והפעילו. לא נדרשות הרשאות מנהל. הקובץ לא חתום, ולכן Windows עלול להציג אזהרה.

**שפה:** התוכנה נפתחת בשפה של Windows, ואפשר להחליף בין עברית לאנגלית בלחיצה ימנית על החץ.

**חשוב לדעת:** התוכנה לא מודדת את מהירות המאוורר עצמו אלא מסיקה מהעומס, והיא לא תחליף לאנטי-וירוס.

## License

[MIT](LICENSE)
