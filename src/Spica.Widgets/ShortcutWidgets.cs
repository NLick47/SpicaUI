using System;
using Spica.Runtime;

namespace Spica.Widgets;

public static class ShortcutWidgets
{
    extension(ref Ui ui)
    {
        /// <summary>
        /// 注册当前帧生效的键盘快捷键。焦点在文本输入框或上一帧有焦点控件声明消费该键时跳过，
        /// 除非 allowInTextInput 明确允许。
        /// </summary>
        public bool Shortcut(KeyCode key, KeyModifiers modifiers, bool allowInTextInput = false)
        {
            var ctx = ui.Context;
            if (!allowInTextInput && (ctx.TextInputFocused || ctx.WasKeyCaptured(key))) return false;
            return ctx.Input.ConsumeShortcut(key, modifiers);
        }

        public bool Shortcut(KeyCode key, bool allowInTextInput = false)
            => ui.Shortcut(key, KeyModifiers.None, allowInTextInput);

        public bool Shortcut(KeyCode key, KeyModifiers modifiers, Action action, bool allowInTextInput = false)
        {
            if (!ui.Shortcut(key, modifiers, allowInTextInput)) return false;
            action();
            return true;
        }

        public bool Shortcut(KeyCode key, Action action, bool allowInTextInput = false)
            => ui.Shortcut(key, KeyModifiers.None, action, allowInTextInput);
    }
}
