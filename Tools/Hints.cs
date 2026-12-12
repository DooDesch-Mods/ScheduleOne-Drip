using DooDesch.Localization;
using UnityEngine;
using Il2CppScheduleOne.DevUtilities;
using Il2CppScheduleOne.UI.Input;
using Bindings = Il2CppSystem.Collections.Generic.List<Il2CppScheduleOne.UI.Input.InputPromptsBindingData>;
using Labels = Il2CppSystem.Collections.Generic.List<string>;

namespace Drip;

public sealed partial class Mod
{
    const string Panel = "drip.tools";
    InputPromptsUI hints;
    int hintMode;
    bool hintFailed;

    void Hints(int mode)
    {
        if (mode == hintMode && (mode == 0 || hints != null)) return;
        try
        {
            if (hints != null) hints.RemovePanel(Panel);
            hints = null;
            hintMode = 0;
            if (mode == 0 || hintFailed || !Singleton<InputPromptsManager>.InstanceExists) return;
            var manager = Singleton<InputPromptsManager>.Instance;
            var list = manager._bindingDataList;
            if (list == null || list.Count == 0 || manager._inputPromptsUI == null) return;
            hints = manager._inputPromptsUI;
            if (!hints.AddPanel(Panel, EInputPromptPosition.BottomLeftInGame))
                throw new InvalidOperationException("Drip prompt panel already exists");
            InputPromptsBindingData Binding(string path)
            {
                for (int i = 0; i < list.Count; i++)
                    if (list[i] != null && string.Equals(list[i].ControlPath, path, StringComparison.OrdinalIgnoreCase)) return list[i];
                return null;
            }
            void Row(string label, params (string path, string key)[] controls)
            {
                var keys = new Bindings();
                var names = new Labels();
                foreach (var (path, key) in controls)
                {
                    var binding = Binding(path);
                    if (binding == null) throw new InvalidOperationException("Missing input icon " + path);
                    keys.Add(binding);
                    names.Add(key);
                }
                hints.AddPrompt(Panel, label, Color.white, keys, false, names);
            }
            Row(L10n.T(mode == 2 ? "Wipe" : mode == 3 ? "Select" : "Spray"), ("<Mouse>/leftButton", ""));
            if (mode == 1) Row(L10n.T("Color & cap"), ("<Mouse>/rightButton", ""));
            var z = ("<Keyboard>/z", "Z");
            Row(L10n.T("Undo"), z);
            Row(L10n.T("Redo"), ("<Keyboard>/shift", "Shift"), z);
            hintMode = mode;
        }
        catch (Exception ex)
        {
            hintFailed = true;
            LoggerInstance.Warning("Drip tool hints unavailable: " + ex);
            if (hints != null) hints.RemovePanel(Panel);
            hints = null;
            hintMode = 0;
        }
    }
}
