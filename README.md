# Prompt Enhancer

A small Windows tray program that rewrites selected text into a clearer, more professional prompt, using DeepSeek. It works in browsers, editors, chat apps and most other programs.

## Start

1. Build the program once (see [Build](#build)), then double-click `dist\PromptEnhancer.exe`. It needs 64-bit Windows 10 or 11 and nothing else.
2. Paste your DeepSeek API key ([get one here](https://platform.deepseek.com/api_keys)), press **Test key**, then **Save**.
3. Tick **Start with Windows** if you want it always available.

The program lives in the tray, next to the clock. Double-click its icon, or open the program again, to get back to the settings.

## Use

1. Select text in any program.
2. Right-click it and press the green **Enhance** button beside the menu, or press **Ctrl+Alt+E**.
3. The new prompt appears in a panel. Change the options at any time; it rewrites straight away and remembers your choice.
   - **Language:** same as original, English, or Arabic
   - **Length:** short (1 to 3 sentences), medium (1 or 2 paragraphs), or long (detailed, with sections)
4. Edit it if you like, then choose **Replace selection** (Ctrl+Enter) or **Copy**. Esc closes the panel.

The panel does not take over the keyboard, so your text stays selected in the other program. Click inside the panel to edit the prompt or to use Ctrl+Enter.

## Good to know

- Windows does not let a program add an item to every other program's right-click menu, so the button appears next to the menu instead of inside it.
- On text you cannot edit, such as a web page, use **Copy**. **Replace selection** has nowhere to paste.
- Some programs cannot be read automatically. The panel then asks you to press Ctrl+C yourself. When the new prompt is ready, choose **Copy** and press Ctrl+V over the selected text.
- If the button does not appear in some program, use the keyboard shortcut.
- It cannot reach programs that run as administrator unless it also runs as administrator.
- Selected text is sent to DeepSeek only when you choose Enhance. The key is stored encrypted for your Windows account in `dist\settings.json`; it will not work if copied to another PC.
- Antivirus programs may scan the program the first time it runs, which can delay it by up to a minute.

## Build

```powershell
powershell -ExecutionPolicy Bypass -File build.ps1
```

This uses the C# compiler included in Windows. Exit the program from the tray first. The `dist` folder is not part of the repository, because it also holds your settings and key. Add `-Test` to run the copy and paste checks; they use the mouse, keyboard and clipboard for up to a minute, so leave the PC alone until they finish. They need Microsoft Edge. The instructions sent to DeepSeek are in `src\DeepSeek.cs`, in the `PromptText` class.
