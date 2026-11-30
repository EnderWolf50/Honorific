using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Numerics;
using System.Text;
using Dalamud.Game.ClientState.Objects.Enums;
using Dalamud.Game.ClientState.Objects.SubKinds;
using Dalamud.Game.ClientState.Objects.Types;
using Dalamud.Game.Config;
using Dalamud.Interface;
using Dalamud.Interface.Colors;
using Dalamud.Interface.Components;
using Dalamud.Interface.ImGuiSeStringRenderer;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Utility.Raii;
using Dalamud.Interface.Windowing;
using Dalamud.Memory;
using Dalamud.Utility;
using FFXIVClientStructs.FFXIV.Client.Game;
using FFXIVClientStructs.FFXIV.Client.Game.Object;
using FFXIVClientStructs.FFXIV.Client.System.Framework;
using FFXIVClientStructs.FFXIV.Client.UI.Misc;
using FFXIVClientStructs.Interop;
using Dalamud.Bindings.ImGui;
using Honorific.Gradient;
using Lumina.Excel.Sheets;
using Newtonsoft.Json;

namespace Honorific; 

public class ConfigWindow : Window {
    private readonly PluginConfig config;
    private readonly Plugin plugin;
    private Stopwatch configModifiedStopwatch = new();

    public ConfigWindow(string name, Plugin plugin, PluginConfig config) : base(name, ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.NoScrollWithMouse) {
        this.config = config;
        this.plugin = plugin;
    }

    public override void PreDraw() {
        SizeConstraints = new WindowSizeConstraints {
            MinimumSize = new Vector2(800, 400),
            MaximumSize = ImGuiHelpers.MainViewport.Size * 1 / ImGuiHelpers.GlobalScale * 0.95f
        };
    }
    
    private Vector2 iconButtonSize = new(16);
    private float checkboxSize = 36;

    private string gameTitleSearch = string.Empty;
    private string locationSearch = string.Empty;
    private Vector3? dragColour;
    private bool dragging;
    private readonly Stopwatch delayError = Stopwatch.StartNew();

    public void DrawCharacterList(string highlightName, uint highlightWorld) {

        foreach (var (worldId, characters) in config.WorldCharacterDictionary.ToArray()) {
            var world = PluginService.Data.GetExcelSheet<World>().GetRowOrDefault(worldId);
            if (world == null) continue;
            
            ImGui.TextDisabled($"{world.Value.Name.ExtractText()}");
            ImGui.Separator();

            foreach (var (name, characterConfig) in characters.ToArray()) {
                var id = $"{name}##{world.Value.Name.ExtractText()}";
                using (ImRaii.PushColor(ImGuiCol.Text, 0xFFAA55FF, highlightName.Equals(name, StringComparison.InvariantCultureIgnoreCase) && highlightWorld == worldId)) {
                    if (ImGui.Selectable(id, selectedCharacter == characterConfig)) {
                        selectedCharacter = characterConfig;
                        selectedName = name;
                        selectedWorld = world.Value.RowId;
                    }
                }
                
                if (ImGui.BeginPopupContextItem(id)) {
                    if (ImGui.Selectable(Loc.F("Remove '{0} @ {1}' from Config", name, world.Value.Name.ExtractText()))) {
                        characters.Remove(name);
                        if (selectedCharacter == characterConfig) selectedCharacter = null;
                        if (characters.Count == 0) {
                            config.WorldCharacterDictionary.Remove(worldId);
                        }
                    }

                    if (PluginService.PlayerState.ContentId != 0 && ImGui.Selectable(Loc.F("Identify as '{0} @ {1}'", name, world.Value.Name.ExtractText()))) {
                        config.IdentifyAs[PluginService.PlayerState.ContentId] = (name, world.Value.RowId);
                    }
                    
                    ImGui.EndPopup();
                }
            }

            ImGuiHelpers.ScaledDummy(10);
        }

        
        if (Plugin.IsDebug && Plugin.IpcAssignedTitles.Count > 0) {
            ImGui.TextDisabled(Loc.T("[DEBUG] IPC Assignments"));
            ImGui.Separator();

            foreach (var objectId in Plugin.IpcAssignedTitles.Keys.ToArray()) {
                var chr = PluginService.Objects.FirstOrDefault(c => c.EntityId == objectId);
                if (chr is not IPlayerCharacter pc) continue;
                

                var world = PluginService.Data.GetExcelSheet<World>().GetRowOrDefault(pc.HomeWorld.RowId);
                if (world == null) continue;
                if (ImGui.Selectable($"{chr.Name}##{world.Value.Name.ExtractText()}##ipc", selectedName == chr.Name.TextValue && selectedWorld == pc.HomeWorld.RowId)) {
                    config.TryGetCharacterConfig(chr.Name.TextValue, pc.HomeWorld.RowId, out selectedCharacter);
                    selectedCharacter ??= new CharacterConfig();
                    selectedName = pc.Name.TextValue;
                    selectedWorld = world.Value.RowId;
                }
                ImGui.SameLine();
                ImGui.TextDisabled(world.Value.Name.ExtractText());
            }
            
            ImGuiHelpers.ScaledDummy(10);
        }
        
    }

    private CharacterConfig? selectedCharacter;
    private string selectedName = string.Empty;
    private uint selectedWorld;
    private float kofiButtonOffset;
    private bool showSupporterCheckbox;

    private CustomTitle forcedTitleCommandGeneratorTitle = new();
    
    public override void Draw() {
        var modified = false;
        ImGui.BeginGroup();
        {
            if (ImGui.BeginChild("character_select", ImGuiHelpers.ScaledVector2(240, 0) - iconButtonSize with { X = 0 }, true)) {

                var name = PluginService.Objects.LocalPlayer?.Name.TextValue ?? string.Empty;
                var homeWorld = PluginService.Objects.LocalPlayer?.HomeWorld.RowId ?? 0;
                
                if (config.IdentifyAs.TryGetValue(PluginService.PlayerState.ContentId, out var identifyAs)) {
                    var worldName = PluginService.Data.GetExcelSheet<World>().GetRowOrDefault(identifyAs.Item2)?.Name.ExtractText() ?? Loc.F("UnknownWorld#{0}", identifyAs.Item2);
                    ImGui.Text(Loc.T("Current Identity:"));
                    ImGui.SameLine();
                    if (ImGui.SmallButton(Loc.T("Reset"))) {
                        config.IdentifyAs.Remove(PluginService.PlayerState.ContentId);
                    } else {
                        (name, homeWorld) = identifyAs;
                        ImGui.Text($"\t{name}\n\t\t@ {worldName}");
                        
                    }
                    ImGui.Separator();
                }
                
                DrawCharacterList(name, homeWorld);
            }
            ImGui.EndChild();

            var charListSize = ImGui.GetItemRectSize().X;

            if (PluginService.Objects.LocalPlayer != null) {
                if (ImGuiComponents.IconButton(FontAwesomeIcon.User)) {
                    if (PluginService.Objects.LocalPlayer != null) {
                        var characterName = PluginService.Objects.LocalPlayer.Name.TextValue;
                        var homeWorld = PluginService.Objects.LocalPlayer.HomeWorld.RowId;
                        
                        if (config.IdentifyAs.TryGetValue(PluginService.PlayerState.ContentId, out var identifyAs)) {
                            (characterName, homeWorld) = identifyAs;
                        }
                        
                        config.TryAddCharacter(characterName, homeWorld);
                    }
                }
                
                if (ImGui.IsItemHovered()) ImGui.SetTooltip(Loc.T("Add current character"));
                
                ImGui.SameLine();
                if (ImGuiComponents.IconButton(FontAwesomeIcon.DotCircle)) {
                    if (PluginService.Targets.Target is IPlayerCharacter pc) {
                        config.TryAddCharacter(pc.Name.TextValue, pc.HomeWorld.RowId);
                    }
                }
                if (ImGui.IsItemHovered()) ImGui.SetTooltip(Loc.T("Add targeted character"));
                ImGui.SameLine();
            }
            
            if (ImGuiComponents.IconButton(FontAwesomeIcon.Cog)) {
                selectedCharacter = null;
                selectedName = string.Empty;
                selectedWorld = 0;
            }
            if (ImGui.IsItemHovered()) ImGui.SetTooltip(Loc.T("Plugin Options"));
            iconButtonSize = ImGui.GetItemRectSize() + ImGui.GetStyle().ItemSpacing;
            
            if (!config.HideKofi) {
                ImGui.SameLine();
                if (kofiButtonOffset > 0) ImGui.SetCursorPosX(MathF.Max(ImGui.GetCursorPosX(), charListSize - kofiButtonOffset + ImGui.GetStyle().WindowPadding.X));
                if (ImGuiComponents.IconButtonWithText(FontAwesomeIcon.Coffee, Loc.T("Support"), new Vector4(1, 0.35f, 0.35f, 1f), new Vector4(1, 0.35f, 0.35f, 0.9f), new Vector4(1, 0.35f, 0.35f, 75f))) {
                    Util.OpenLink("https://ko-fi.com/Caraxi");
                }
                if (ImGui.IsItemHovered()) {
                    ImGui.SetTooltip(Loc.T("Support on Ko-fi"));
                }
                kofiButtonOffset = ImGui.GetItemRectSize().X;
            }
            
            
        }
        ImGui.EndGroup();
        
        ImGui.SameLine();
        if (ImGui.BeginChild("character_view", ImGuiHelpers.ScaledVector2(0), true)) {
            if (selectedCharacter != null) {
                var activePlayer = PluginService.Objects.FirstOrDefault(t => t is IPlayerCharacter playerCharacter && ((playerCharacter.ObjectIndex == 0 && config.IdentifyAs.TryGetValue(PluginService.PlayerState.ContentId, out var identity)) ? (identity.Item1 == selectedName && identity.Item2 == selectedWorld) : (playerCharacter.Name.TextValue == selectedName && playerCharacter.HomeWorld.RowId == selectedWorld)));

                if (activePlayer is IPlayerCharacter player) {
                    var option = UiConfigOption.NamePlateNameTitleTypeOther;
                    var optionGroupNameId = 7712U;
                    if (player.StatusFlags.HasFlag(StatusFlags.PartyMember)) {
                        option = UiConfigOption.NamePlateNameTitleTypeParty;
                        optionGroupNameId = 7710;
                    } else if (player.StatusFlags.HasFlag(StatusFlags.AllianceMember)) {
                        option = UiConfigOption.NamePlateNameTitleTypeAlliance;
                        optionGroupNameId = 7711;
                    } else if (player.StatusFlags.HasFlag(StatusFlags.Friend)) {
                        option = UiConfigOption.NamePlateNameTitleTypeFriend;
                        optionGroupNameId = 7719;
                    } else if (player == PluginService.Objects.LocalPlayer) {
                        option = UiConfigOption.NamePlateNameTitleTypeSelf;
                        optionGroupNameId = 7700;
                    }
                    if (PluginService.GameConfig.TryGet(option, out bool isTitleVisible)) {
                        if (!isTitleVisible) {
                            var groupName = PluginService.Data.GetExcelSheet<Addon>()!.GetRow(optionGroupNameId)!.Text.ToDalamudString().TextValue;
                            var settingName = PluginService.Data.GetExcelSheet<Addon>()!.GetRow(7706)!.Text.ToDalamudString().TextValue;
                            var text = Loc.F("The title of this character is currently hidden by the game options:\n\t{0} / {1}", groupName, settingName);
                            var textSize = ImGui.CalcTextSize(text);
                            ImGui.PushStyleVar(ImGuiStyleVar.ChildBorderSize, 3);
                            ImGui.PushStyleColor(ImGuiCol.Border, 0x880000FF);
                            if (ImGui.BeginChild("warning", new Vector2(ImGui.GetContentRegionAvail().X, textSize.Y + ImGui.GetStyle().WindowPadding.Y * 2), true)) {
                                ImGui.Text($"{text}");
                            }
                            ImGui.EndChild();
                            ImGui.PopStyleVar();
                            ImGui.PopStyleColor();
                        }
                    }
                }
                
                if (Plugin.IsDebug && ImGui.TreeNode(Loc.T("DEBUG INFO"))) {
                    
                    if (activePlayer is IPlayerCharacter pc && plugin.TryGetTitle(pc, out var expectedTitle) && expectedTitle != null) {
                        ImGui.TextDisabled(Loc.F("Active Object: {0}", activePlayer));
                        unsafe {
                            var raptureAtkModule = Framework.Instance()->GetUIModule()->GetRaptureAtkModule();
                            var titleVisible = false;
                            for (var i = 0; i < 50 && i < raptureAtkModule->NameplateInfoCount; i++) {
                                var npi = raptureAtkModule->NamePlateInfoEntries.GetPointer(i);
                                if (npi->ObjectId.ObjectId == pc.EntityId) {
                                    titleVisible = true;
                                    ImGui.Text(Loc.F("NamePlateStruct: [{0:X}] for {1:X8}", (ulong)npi, npi->ObjectId.ObjectId));
                                    Util.ShowStruct(*npi, (ulong) npi, true, [$"{(ulong)npi:X}"]);

                                    var expectedTitleSeString = expectedTitle.ToSeString(expectedTitle.IsOriginal || !config.DisableQuotes, config.ShowColoredTitles, config.EnableAnimation);

                                    var currentTitle = MemoryHelper.ReadSeString(&npi->DisplayTitle);
                                    ImGui.Text(Loc.T("Current Title:"));
                                    ImGui.Indent();
                                    foreach(var p in currentTitle.Payloads) ImGui.Text($"{p}");
                                    ImGui.Unindent();
                                    var titleDisplayed = Plugin.DisplayedTitles.TryGetValue(activePlayer.GameObjectId, out var dalamudDisplayedTitle);
                                    if (titleDisplayed) {
                                        ImGui.Text(Loc.T("Displayed Title:"));
                                        ImGui.SameLine();
                                        ImGui.TextDisabled(Loc.T("According to Dalamud"));
                                        ImGui.Indent();
                                        if (dalamudDisplayedTitle.Visible) {
                                            foreach(var p in dalamudDisplayedTitle.Title.Payloads) ImGui.Text($"{p}");
                                        } else {
                                            ImGui.Text(Loc.T("Title is Hidden"));
                                        }
                                        
                                        ImGui.Unindent();
                                    }
                                    
                                    ImGui.Text(Loc.T("Expected Title:"));
                                    ImGui.Indent();
                                    foreach(var p in expectedTitleSeString.Payloads) ImGui.Text($"{p}");
                                    ImGui.Unindent();
                                    ImGui.Text(Loc.F("Titles Match?: {0}", currentTitle.IsSameAs(expectedTitleSeString, out _)));
                                    if (titleDisplayed) {
                                        ImGui.SameLine();
                                        ImGui.Text("/");
                                        ImGui.SameLine();
                                        ImGui.Text($"{dalamudDisplayedTitle.Title.IsSameAs(expectedTitleSeString, out _)}");
                                    }
                                }
                            }

                            if (!titleVisible) {
                                ImGui.Text(Loc.T("Title not currently visible."));
                            }
                            
                        }
                    } else {
                        ImGui.TextDisabled(Loc.T("Character is not currently in world."));
                    }

                    ImGui.TreePop();
                }
                
                if (activePlayer != null && Plugin.IpcAssignedTitles.TryGetValue(activePlayer.EntityId, out var title)) {
                    ImGui.Text(Loc.T("This character's title is currently assigned by another plugin."));
                    if (Plugin.IsDebug && ImGui.Button(Loc.T("Clear IPC Assignment"))) {
                        Plugin.IpcAssignedTitles.Remove(activePlayer.EntityId);
                    }
                    
                    ImGui.BeginDisabled();
                    
                    if (ImGui.BeginTable("TitlesTable", config.ShowColoredTitles ? 5 : 3)) {
                        ImGui.TableSetupColumn("##enable", ImGuiTableColumnFlags.WidthFixed, checkboxSize * 4 + 3);
                        ImGui.TableSetupColumn(Loc.T("Title"), ImGuiTableColumnFlags.WidthFixed, 150 * ImGuiHelpers.GlobalScale);
                        ImGui.TableSetupColumn(Loc.T("Prefix"), ImGuiTableColumnFlags.WidthFixed, checkboxSize * 2);
                        if (config.ShowColoredTitles) {
                            ImGui.TableSetupColumn(Loc.T("Colour"), ImGuiTableColumnFlags.WidthFixed, checkboxSize * 2);
                            ImGui.TableSetupColumn(Loc.T("Glow"), ImGuiTableColumnFlags.WidthFixed, checkboxSize * 2);
                        }
                        ImGui.TableSetupColumn("##condition", ImGuiTableColumnFlags.WidthStretch);
                        ImGui.TableHeadersRow();


                        ImGui.TableNextColumn();
                        DrawTitleCommon(title, ref modified);

                        ImGui.EndTable();
                    }
                    
                    ImGui.EndDisabled();
                    return;
                }
                
                
                
                if (ImGui.Button(Loc.T("Export Titles to Clipboard"))) {
                    var export = JsonConvert.SerializeObject(selectedCharacter);
                    using var str = new MemoryStream();
                    using (var gzStr = new GZipStream(str, CompressionMode.Compress)) {
                        gzStr.Write(Encoding.UTF8.GetBytes(export));
                    }
                    ImGui.SetClipboardText(Convert.ToBase64String(str.ToArray()));
                }
                
                ImGui.SameLine();
                using (ImRaii.Disabled(!(ImGui.GetIO().KeyShift ^ (ImGui.GetIO().KeyAlt && ImGui.GetIO().KeyCtrl)))) {
                    if (ImGui.Button(Loc.T("Import Titles from Clipboard"))) {
                        try {
                            var b64 = ImGui.GetClipboardText();
                            var bytes = Convert.FromBase64String(b64);
                            using var str = new MemoryStream(bytes);
                            using var gzStream = new GZipStream(str, CompressionMode.Decompress);
                            using var outStr = new MemoryStream();
                            gzStream.CopyTo(outStr);
                            var outBytes = outStr.ToArray();
                            var json = Encoding.UTF8.GetString(outBytes);

                            var importedCharacter = JsonConvert.DeserializeObject<CharacterConfig>(json);
                            if (importedCharacter is { CustomTitles: { }, DefaultTitle: { } }) {

                                if (ImGui.GetIO().KeyShift) {
                                    var i = selectedCharacter.CustomTitles.Count;
                                    selectedCharacter.CustomTitles.AddRange(importedCharacter.CustomTitles);
                                    selectedCharacter.CustomTitles.Add(importedCharacter.DefaultTitle);
                                    // Remake IDs
                                    for (;i < selectedCharacter.CustomTitles.Count; i++) {
                                        selectedCharacter.CustomTitles[i].UniqueId = string.Empty;
                                        selectedCharacter.CustomTitles[i].GetUniqueId(selectedCharacter);
                                    }
                                } else if (ImGui.GetIO().KeyAlt && ImGui.GetIO().KeyCtrl) {
                                    selectedCharacter.CustomTitles.Clear();
                                    selectedCharacter.CustomTitles.AddRange(importedCharacter.CustomTitles);
                                    selectedCharacter.DefaultTitle = importedCharacter.DefaultTitle;
                                }
                                
                                
                            }
                        } catch (Exception ex) {
                            PluginService.Log.Error(ex, "Error decoding clipboard text");
                        }
                    }
                }

                if (ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled)) {
                    ImGui.BeginTooltip();
                    ImGui.Text(Loc.T("Hold SHIFT to import titles, keeping existing titles."));
                    ImGui.TextDisabled(Loc.T("Hold CTRL and ALT to import titles, replacing existing titles."));
                    ImGui.EndTooltip();
                }

                DrawCharacterView(selectedCharacter, activePlayer, ref modified);
            } else {
                
                ImGui.Text(Loc.T("Honorific Options"));
                ImGui.Separator();

                ImGui.Checkbox(Loc.T("Display Coloured Titles"), ref config.ShowColoredTitles);
                if (config.ShowColoredTitles) ImGui.Checkbox(Loc.T("Allow title animations"), ref config.EnableAnimation);
                ImGui.Checkbox(Loc.T("Display titles in 'Examine' window."), ref config.ApplyToInspect);
                ImGui.Checkbox(Loc.T("Display preview in config window."), ref config.DisplayPreviewInConfigWindow);
                ImGui.Checkbox(Loc.T("Attempt to reduce nameplate flashing"), ref config.EnableAntiFlashing);
                
                if (ImGuiExt.TriStateCheckbox("##HideVanillaAll", out var setAll, config.HideVanillaSelf, config.HideVanillaParty, config.HideVanillaAlliance, config.HideVanillaFriends, config.HideVanillaOther)) {
                    if (setAll != null) {
                        config.HideVanillaSelf = setAll.Value;
                        config.HideVanillaParty = setAll.Value;
                        config.HideVanillaAlliance = setAll.Value;
                        config.HideVanillaFriends = setAll.Value;
                        config.HideVanillaOther = setAll.Value;
                    }
                }
                
                ImGui.SameLine();
                if (ImGui.TreeNode(Loc.T("Hide Vanilla Titles"))) {
                    ImGui.Checkbox(Loc.T("Self##HideVanillaSelf"), ref config.HideVanillaSelf);
                    ImGui.Checkbox(Loc.T("Party Members##HideVanillaParty"), ref config.HideVanillaParty);
                    ImGui.Checkbox(Loc.T("Alliance Members##HideVanillaAlliance"), ref config.HideVanillaAlliance);
                    ImGui.Checkbox(Loc.T("Friends##HideVanillaFriends"), ref config.HideVanillaFriends);
                    ImGui.Checkbox(Loc.T("Other Players##HideVanillaOther"), ref config.HideVanillaOther);
                    
                    ImGui.TreePop();
                }
                
                ImGui.SameLine();
                ImGuiComponents.HelpMarker(Loc.T("Hides titles that were not set by honorific."));
                ImGui.Checkbox(Loc.F("Hide {0} and {1} from honorific titles.", "《", "》"), ref config.DisableQuotes);
                ImGui.Checkbox(Loc.T("Hide Ko-fi Support button"), ref config.HideKofi);
                if (ImGui.CollapsingHeader(Loc.T("Supporter Options"))) {
                    using (ImRaii.PushIndent()) {
                        ImGui.TextWrapped(Loc.T("Supporting me on Ko-fi will allow access to extra features within honorific. I can make no guarantee these features will remain available, but I will do my best."));
                        if (ImGui.Button(Loc.T("Support Caraxi on Ko-Fi"))) {
                            Util.OpenLink("https://ko-fi.com/Caraxi");
                            showSupporterCheckbox = true;
                        }

                        if (showSupporterCheckbox || config.IsSupporter) {
                            showSupporterCheckbox = true;
                            ImGui.Checkbox(Loc.T("Tick this box to enable supporter only features"), ref config.IsSupporter);
                        }
                    }
                }
                
                
                
                
                #if DEBUG
                ImGui.Checkbox(Loc.T("[DEBUG] Open config window on startup"), ref config.DebugOpenOnStatup);
                #endif

                if (Plugin.IsDebug && ImGui.TreeNode(Loc.T("Debugging"))) {
                    PerformanceMonitors.DrawTable();
                    ImGui.Separator();

                    var target = PluginService.Targets.SoftTarget ?? PluginService.Targets.Target;
                    if (target is IPlayerCharacter pc) {
                        if (ImGui.Button(Loc.F("Test SET IPC for '{0}'", target.Name.TextValue))) {
                            PluginService.PluginInterface.GetIpcSubscriber<uint, string, object>("Honorific.SetCharacterTitle").InvokeAction(pc.ObjectIndex, JsonConvert.SerializeObject(new TitleData {Color = new Vector3(1, 0, 0), Glow = new Vector3(0, 1, 0), Title = "Test Title", IsPrefix = true}));
                        }
                        
                        if (ImGui.Button(Loc.F("Test SET IPC for '{0}' with Gradient", target.Name.TextValue))) {
                            PluginService.PluginInterface.GetIpcSubscriber<uint, string, object>("Honorific.SetCharacterTitle").InvokeAction(pc.ObjectIndex, JsonConvert.SerializeObject(new TitleData {Color = new Vector3(1, 0, 0), GradientColourSet = Random.Shared.Next(GradientSystem.NumColourSets), GradientAnimationStyle = (GradientAnimationStyle) Random.Shared.Next(0, 2), Title = "Test Title", IsPrefix = true}));
                        }
                                                
                        if (ImGui.Button(Loc.F("Test SET IPC for '{0}' with Old Gradient", target.Name.TextValue))) {
                            PluginService.PluginInterface.GetIpcSubscriber<uint, string, object>("Honorific.SetCharacterTitle").InvokeAction(pc.ObjectIndex, JsonConvert.SerializeObject(new TitleData {Color = new Vector3(1, 0, 0), RainbowMode = Random.Shared.Next(1, 10), Title = "Test Title", IsPrefix = true}));
                        }
                        
                        if (ImGui.Button(Loc.F("Test CLEAR IPC for '{0}'", target.Name.TextValue))) {
                            PluginService.PluginInterface.GetIpcSubscriber<uint, object>("Honorific.ClearCharacterTitle").InvokeAction(pc.ObjectIndex);
                        }
                        ImGui.Separator();

                        IpcProvider.ShowDebugString();
                        
                        ImGui.Separator();
                    }


                    if (ImGui.BeginTable("nameplates", 5)) {
                        
                        ImGui.TableSetupColumn(Loc.T("Index"), ImGuiTableColumnFlags.WidthFixed, ImGuiHelpers.GlobalScale * 40);
                        ImGui.TableSetupColumn("ObjectID", ImGuiTableColumnFlags.WidthFixed, ImGuiHelpers.GlobalScale * 120);
                        ImGui.TableSetupColumn(Loc.T("Name"), ImGuiTableColumnFlags.WidthFixed, ImGuiHelpers.GlobalScale * 180);
                        ImGui.TableSetupColumn(Loc.T("Title"), ImGuiTableColumnFlags.WidthFixed, ImGuiHelpers.GlobalScale * 180);
                        ImGui.TableSetupColumn(Loc.T("Data"), ImGuiTableColumnFlags.WidthStretch);

                        
                        ImGui.TableHeadersRow();
                        unsafe {
                            var ratkm = Framework.Instance()->GetUIModule()->GetRaptureAtkModule();
                            for (var i = 0; i < 50 && i < ratkm->NameplateInfoCount; i++) {
                                var npi = ratkm->NamePlateInfoEntries.GetPointer(i);
                                if (npi->ObjectId.ObjectId == 0 && !ImGui.GetIO().KeyShift) continue;
                                var color = plugin.ModifiedNamePlates.ContainsKey((ulong)npi);
                                ImGui.PushID($"namePlateInfo_{i}");
                                if (color) ImGui.PushStyleColor(ImGuiCol.Text, ImGuiColors.DalamudOrange);
                                ImGui.TableNextColumn();
                                ImGui.Text($"{i:00}");
                                ImGui.TableNextColumn();
                                ImGui.Text($"{npi->ObjectId.ObjectId:X8}:{npi->ObjectId.Type:X2}");
                                ImGui.TableNextColumn();
                                var name = MemoryHelper.ReadSeString(&npi->Name);
                                ImGui.Text($"{name.TextValue}");
                                ImGui.TableNextColumn();
                                var title = MemoryHelper.ReadSeString(&npi->DisplayTitle);
                                ImGui.Text($"{title.TextValue}");
                                if (color) ImGui.PopStyleColor();
                                ImGui.TableNextColumn();
                                Util.ShowStruct(npi);
                                var obj = GameObjectManager.Instance()->Objects.GetObjectByGameObjectId(npi->ObjectId);
                                if (obj == null) {
                                    ImGui.Text(Loc.T("No Object"));
                                } else {
                                    ImGui.Text(obj->NameString);
                                    ImGui.SameLine();
                                    Util.ShowStruct(obj);
                                }

                                ImGui.PopID();
                            }
                        }
                        
                        ImGui.EndTable();
                    }
                }


                if (ImGui.CollapsingHeader(Loc.T("Commands"))) {
                    
                    using (ImRaii.PushIndent()) {
                        if (ImGui.CollapsingHeader(Loc.T("Toggle Titles"), ImGuiTreeNodeFlags.DefaultOpen)) {
                            using (ImRaii.PushIndent()) {
                                using (ImRaii.PushStyle(ImGuiStyleVar.ItemSpacing, Vector2.Zero)) {
                                    ImGui.TextColored(ImGuiColors.DalamudWhite2, "/honorific title");
                                    ImGui.SameLine();
                                    ImGui.TextColored(ImGuiColors.DalamudOrange, " <enable|disable|toggle>");
                                    if (ImGui.IsItemHovered()) ImGui.SetTooltip(Loc.T("Any one of Enable, Disable, or Toggle"));
                                    ImGui.SameLine();
                                    ImGui.TextColored(ImGuiColors.DalamudViolet, " <title>");
                                    if (ImGui.IsItemHovered()) ImGui.SetTooltip(Loc.T("Any configured title on the active character.\nIf multiple titles are configured with the same text, only the first listed will be used.\n\nA titles Unique ID may also be used, which can be obtained by right clicking the enable checkbox."));
                                }
                        
                                ImGui.Spacing();
                                ImGui.Text(Loc.T("Enable, Disable, or Toggle a title on the current character."));
                            }
                        }
                        
                        if (ImGui.CollapsingHeader(Loc.T("Forced Titles"), ImGuiTreeNodeFlags.DefaultOpen)) {
                            using (ImRaii.PushIndent()) {
                                
                                
                                using (ImRaii.PushStyle(ImGuiStyleVar.ItemSpacing, Vector2.Zero)) {
                                    
                                    ImGui.TextColored(ImGuiColors.DalamudWhite2, "/honorific force set");
                                    ImGui.SameLine();
                                    ImGui.TextColored(ImGuiColors.DalamudViolet, " <title>");
                                    if (ImGui.IsItemHovered()) ImGui.SetTooltip(Loc.T("Title Text"));
                                    ImGui.SameLine();
                                    ImGui.TextColored(ImGuiColors.DalamudWhite2, " | ");
                                    ImGui.SameLine();
                                    ImGui.TextColored(ImGuiColors.ParsedPink, "[prefix|suffix]");
                                    if (ImGui.IsItemHovered()) ImGui.SetTooltip(Loc.T("(Optional) Prefix or Suffix\nSets the title to prefix or suffix position."));
                                    ImGui.SameLine();
                                    ImGui.TextColored(ImGuiColors.DalamudWhite2, " | ");
                                    ImGui.SameLine();
                                    ImGui.TextColored(ImGuiColors.ParsedPink, "#<HexColor>");
                                    if (ImGui.IsItemHovered()) ImGui.SetTooltip(Loc.T("(Optional) #RRGGBB hex colour code for the main colour of the title."));
                                    ImGui.SameLine();
                                    ImGui.TextColored(ImGuiColors.DalamudWhite2, " | ");
                                    ImGui.SameLine();
                                    ImGui.TextColored(ImGuiColors.ParsedPink, "#<HexGlow>");
                                    if (ImGui.IsItemHovered()) ImGui.SetTooltip(Loc.T("(Optional) #RRGGBB hex colour code for the glow colour of the title.\nCan only be used if the main colour is set."));
                                }
                                ImGui.TextColored(ImGuiColors.DalamudWhite2, "/honorific force clear");
                                
                                ImGui.Spacing();

                                ImGui.Text(Loc.T("Sets a title that will override all other configured titles."));


                                if (ImGui.TreeNode(Loc.T("Command Generator"))) {
                                    
                                    var b = false;
                                
                                    if (ImGui.BeginTable("CommandGeneratorTitleTable", 5)) {
                                        var t = forcedTitleCommandGeneratorTitle;
                                        ImGui.TableSetupColumn(Loc.T("Title"), ImGuiTableColumnFlags.WidthFixed, 150 * ImGuiHelpers.GlobalScale);
                                        ImGui.TableSetupColumn(Loc.T("Prefix"), ImGuiTableColumnFlags.WidthFixed, checkboxSize * 2);
                                        ImGui.TableSetupColumn(Loc.T("Colour"), ImGuiTableColumnFlags.WidthFixed, checkboxSize * 2);
                                        ImGui.TableSetupColumn(Loc.T("Glow"), ImGuiTableColumnFlags.WidthFixed, checkboxSize * 2);
                                        ImGui.TableSetupColumn("", ImGuiTableColumnFlags.WidthStretch);
                                        ImGui.TableHeadersRow();
                                        DrawTitleCommon(t, ref b);


                                        string c;
                                        if (string.IsNullOrWhiteSpace(t.Title)) {
                                            c = "/honorific force clear";
                                        } else {
                                            c = $"/honorific force set {t.Title}";
                                            if (t.IsPrefix) c += " | prefix";
                                            if (t.Color != null) {
                                                c += " | #";
                                                c += $"{(byte)(t.Color.Value.X * 255):X2}";
                                                c += $"{(byte)(t.Color.Value.Y * 255):X2}";
                                                c += $"{(byte)(t.Color.Value.Z * 255):X2}";

                                                if (t.GradientColourSet != null) {
                                                    c += $" | +{t.GradientColourSet}/{t.GradientAnimationStyle??GradientAnimationStyle.Static}";
                                                } else if (t.Glow != null) {
                                                    c += " | #";
                                                    c += $"{(byte)(t.Glow.Value.X * 255):X2}";
                                                    c += $"{(byte)(t.Glow.Value.Y * 255):X2}";
                                                    c += $"{(byte)(t.Glow.Value.Z * 255):X2}";
                                                }
                                            }
                                        }

                                        if (ImGui.GetContentRegionAvail().X > ImGui.CalcTextSize(c).X + ImGui.GetStyle().FramePadding.X * 2) {
                                            ImGui.SetNextItemWidth(ImGui.GetContentRegionAvail().X);
                                            ImGui.InputText("##commandOutput", ref c, 255, ImGuiInputTextFlags.ReadOnly | ImGuiInputTextFlags.AutoSelectAll);
                                            ImGui.EndTable();
                                        } else {
                                            ImGui.EndTable();
                                            ImGui.SetNextItemWidth(ImGui.GetContentRegionAvail().X);
                                            ImGui.InputText("##commandOutput", ref c, 255, ImGuiInputTextFlags.ReadOnly | ImGuiInputTextFlags.AutoSelectAll);
                                        }
                                    }

                                    ImGui.TreePop();
                                }
                            }
                        }
                    }
                }

                if (config.IsSupporter && config.ShowGradientBuilder && ImGui.CollapsingHeader(Loc.T("Gradient Builder"))) {
                    ImGui.TextColoredWrapped(ImGuiColors.DalamudGrey, Loc.T("The Gradient Builder is for me to create new preset designs. It is not intended for use by end users, but I've left it available to allow people to create them to share with me to add. You will not be able to use any gradient you create on a title."));
                    GradientSystem.DrawGradientBuilder();
                }
            }
            
        }
        ImGui.EndChild();

        if (modified) {
            configModifiedStopwatch.Restart();
        }

        if (configModifiedStopwatch.ElapsedMilliseconds > 1000) {
            PluginService.Log.Information("Saving Plugin Config");
            configModifiedStopwatch.Reset();
            PluginService.PluginInterface.SavePluginConfig(config);
        }
    }

    private void DrawCharacterView(CharacterConfig? characterConfig, IGameObject? activeCharacter, ref bool modified) {
        if (characterConfig == null) return;
        
        if (ImGui.BeginTable("TitlesTable", config.ShowColoredTitles ? 6 : 4)) {
            ImGui.TableSetupColumn(Loc.T("Enable"), ImGuiTableColumnFlags.WidthFixed, checkboxSize * 4 + 3);
            ImGui.TableSetupColumn(Loc.T("Title"), ImGuiTableColumnFlags.WidthFixed, 150 * ImGuiHelpers.GlobalScale);
            ImGui.TableSetupColumn(Loc.T("Prefix"), ImGuiTableColumnFlags.WidthFixed, checkboxSize * 2);
            if (config.ShowColoredTitles) {
                ImGui.TableSetupColumn(Loc.T("Colour"), ImGuiTableColumnFlags.WidthFixed, checkboxSize * 2);
                ImGui.TableSetupColumn(Loc.T("Glow"), ImGuiTableColumnFlags.WidthFixed, checkboxSize * 2);
            }
            ImGui.TableSetupColumn(Loc.T("Condition"), ImGuiTableColumnFlags.WidthStretch);
            ImGui.TableHeadersRow();
            
            if (characterConfig.Override.Enabled) {
                ImGui.PushID($"title_override");
                // Override Title
                ImGui.TableNextRow();
                ImGui.TableNextColumn();
                if (ImGui.Button(Loc.T("Clear##ClearOverride"), new Vector2(ImGui.GetContentRegionAvail().X, checkboxSize))) {
                    characterConfig.Override.Enabled = false;
                    characterConfig.Override.Title = string.Empty;
                }

                if (ImGui.IsItemHovered()) {
                    ImGui.SetTooltip(Loc.T("Clear the forced title."));
                }
                
                DrawTitleCommon(characterConfig.Override, ref modified);
                ImGui.TextDisabled(Loc.T("Override Title"));
                if (ImGui.IsItemHovered()) {
                    ImGui.SetTooltip(Loc.T("Title has been assigned using \"/honorific force set\" command."));
                }
                ImGui.PopID();
                ImGui.TableNextRow();
                ImGui.TableNextRow();
            }
            
            var deleteIndex = -1;
            var moveUp = -1;
            for (var i = 0; i < characterConfig.CustomTitles.Count; i++) {
                ImGui.PushID($"title_{i}");
                var title = characterConfig.CustomTitles[i];
                ImGui.TableNextRow();
                ImGui.TableNextColumn();

                ImGui.PushStyleVar(ImGuiStyleVar.ItemSpacing, Vector2.One);
                ImGui.PushFont(UiBuilder.IconFont);

                if (ImGui.Button($"{(char)FontAwesomeIcon.Trash}##delete", new Vector2(checkboxSize)) && ImGui.GetIO().KeyShift) {
                    deleteIndex = i;
                }

                if (ImGui.IsItemHovered() && !ImGui.GetIO().KeyShift) {
                    ImGui.PopFont();
                    ImGui.SetTooltip(Loc.T("Hold SHIFT to delete."));
                    ImGui.PushFont(UiBuilder.IconFont);
                }
                ImGui.SameLine();
                
                if (i > 0) {
                    if (ImGui.Button($"{(char)FontAwesomeIcon.ArrowUp}##up", new Vector2(checkboxSize))) {
                        moveUp = i;
                    }
                } else {
                    ImGui.Dummy(new Vector2(checkboxSize));
                }
                
                ImGui.SameLine();

                if (i < characterConfig.CustomTitles.Count - 1) {
                    if (ImGui.Button($"{(char)FontAwesomeIcon.ArrowDown}##down", new Vector2(checkboxSize))) {
                        moveUp = i + 1;
                    }
                } else {
                    ImGui.Dummy(new Vector2(checkboxSize));
                }
                
                ImGui.SameLine();
                ImGui.PopFont();
                ImGui.PopStyleVar();


                var isDuplicateEnabled = characterConfig.UseRandom == false && i > 0 && characterConfig.CustomTitles.Take(i).Any(t => t.Enabled && t.TitleCondition == title.TitleCondition && t.ConditionParam0 == title.ConditionParam0);
                var isActive = characterConfig.UseRandom && !isDuplicateEnabled && characterConfig.ActiveTitle == title;
                
                using (ImRaii.PushColor(ImGuiCol.CheckMark, ImGui.GetColorU32(ImGuiCol.CheckMark) & 0x40FFFFFF, isDuplicateEnabled)) {
                    using (ImRaii.PushColor(ImGuiCol.CheckMark, ImGuiColors.ParsedGreen, isActive)) {
                        if (ImGui.Checkbox("##enable", ref title.Enabled)) {
                            modified = true;
                        }
                    }
                }

                if (ImGui.IsItemHovered()) {
                    ImGui.BeginTooltip();
                    if (isDuplicateEnabled) ImGui.TextColored(ImGuiColors.DalamudRed, Loc.T("This title will not be used as another title with the same condition precedes it."));
                    if (isActive) ImGui.TextColored(ImGuiColors.ParsedGreen, Loc.T("This is the current active title."));
                    
                    ImGui.Text(Loc.T("Toggle this title"));
                    ImGui.Spacing();
                    ImGui.TextDisabled(Loc.T("Right click to copy toggle command."));
#if DEBUG
                    ImGui.TextDisabled($"{title.GetUniqueId(characterConfig)}");
#endif
                    ImGui.EndTooltip();
                }
                if (ImGui.IsItemClicked(ImGuiMouseButton.Right)) {
                    ImGui.SetClipboardText($"/honorific title toggle {title.GetUniqueId(characterConfig)}");
                }
                
                DrawTitleCommon(title, ref modified);

                ImGui.SetNextItemWidth(ImGui.GetContentRegionAvail().X < 350 * ImGuiHelpers.GlobalScale ? ImGui.GetContentRegionAvail().X : 150 * ImGuiHelpers.GlobalScale);
                if (ImGui.BeginCombo("##conditionType", Loc.T(title.TitleCondition.GetAttribute<DescriptionAttribute>()?.Description ?? $"{title.TitleCondition}"))) {
                    foreach (var v in Enum.GetValues<TitleConditionType>()) {
                        if (ImGui.Selectable(Loc.T(v.GetAttribute<DescriptionAttribute>()?.Description ?? $"{v}"), v == title.TitleCondition)) {
                            if (title.TitleCondition != v) {
                                title.TitleCondition = v;
                                title.ConditionParam0 = 0;
                                title.LocationCondition = null;
                                modified = true;
                            }
                        }
                    }
                    ImGui.EndCombo();
                }

                switch (title.TitleCondition) {
                    case TitleConditionType.None: {
                        break;
                    }
                    case TitleConditionType.ClassJob: {
                        ImGui.SameLine();
                        if (ImGui.GetContentRegionAvail().X < 180 * ImGuiHelpers.GlobalScale) ImGui.NewLine();
                        ImGui.SetNextItemWidth(-1);
                        var selected = PluginService.Data.GetExcelSheet<ClassJob>().GetRowOrDefault((uint)title.ConditionParam0);
                        if (ImGui.BeginCombo("##conditionClassJob", title.ConditionParam0 == 0 ? Loc.T("Select...") : selected?.Abbreviation.ExtractText() ?? Loc.F("Unknown({0}", title.ConditionParam0))) {
                            foreach (var cj in PluginService.Data.GetExcelSheet<ClassJob>()) {
                                if (cj.RowId == 0) continue;
                                if (ImGui.Selectable(cj.Abbreviation.ExtractText(), title.ConditionParam0 == cj.RowId)) {
                                    title.ConditionParam0 = (int)cj.RowId;
                                    modified = true;
                                }
                            }
                            ImGui.EndCombo();
                        }
                        break;
                    }

                    case TitleConditionType.JobRole: {
                        var selected = (ClassJobRole)title.ConditionParam0;
                        ImGui.SameLine();
                        if (ImGui.GetContentRegionAvail().X < 180 * ImGuiHelpers.GlobalScale) ImGui.NewLine();
                        ImGui.SetNextItemWidth(-1);
                        if (ImGui.BeginCombo("##conditionRole", Loc.T(selected.GetAttribute<DescriptionAttribute>()?.Description ?? $"{selected}"))) {
                            foreach (var v in Enum.GetValues<ClassJobRole>()) {
                                if (v == ClassJobRole.None) continue;
                                if (ImGui.Selectable(Loc.T(v.GetAttribute<DescriptionAttribute>()?.Description ?? $"{v}"), v == selected)) {
                                    title.ConditionParam0 = (int) v;
                                }
                            }
                            ImGui.EndCombo();
                        }
                        
                        break;
                    }
                    case TitleConditionType.GearSet: {
                        unsafe {
                            var gearSetModule = RaptureGearsetModule.Instance();

                            var currentGearSetName = string.Empty;
                            var currentGearSet = gearSetModule->GetGearset(title.ConditionParam0);
                            if (currentGearSet != null && currentGearSet->Flags.HasFlag(RaptureGearsetModule.GearsetFlag.Exists)) currentGearSetName = currentGearSet->NameString;

                            if (string.IsNullOrWhiteSpace(currentGearSetName)) currentGearSetName = Loc.F("Gear Set #{0:00}", title.ConditionParam0+1);

                            ImGui.SameLine();
                            if (ImGui.GetContentRegionAvail().X < 180 * ImGuiHelpers.GlobalScale) ImGui.NewLine();
                            ImGui.SetNextItemWidth(-1);
                            if (ImGui.BeginCombo("##conditionGearset", $"[{title.ConditionParam0+1}] {currentGearSetName}")) {
                                for (var gearSetIndex = 0; gearSetIndex < 100; gearSetIndex++) {
                                    var name = string.Empty;
                                    var gearSet = gearSetModule->GetGearset(gearSetIndex);
                                    if (gearSet != null && gearSet->Flags.HasFlag(RaptureGearsetModule.GearsetFlag.Exists)) name = gearSet->NameString;
                                    if (string.IsNullOrWhiteSpace(name)) name = Loc.F("Gear Set #{0:00}", gearSetIndex+1);

                                    if (ImGui.Selectable($"[{gearSetIndex+1:00}] {name}", gearSetIndex == title.ConditionParam0)) {
                                        title.ConditionParam0 = gearSetIndex;
                                    }
                                }
                                
                                ImGui.EndCombo();
                            }
                        }
                        break;
                    }
                    case TitleConditionType.Title: {
                        var titleSheet = PluginService.Data.GetExcelSheet<Title>();
                        if (titleSheet == null) break;
                        
                        string GetDisplayTitle(Title? t) {
                            if (t == null || t?.RowId == 0) return Loc.T("No Title");
                            var masc = t?.Masculine.ExtractText() ?? Loc.T("No Title");
                            var fem = t?.Feminine.ExtractText() ?? Loc.T("No Title");
                            
                            var display = string.Equals(masc, fem, StringComparison.InvariantCultureIgnoreCase) ? masc : $"{masc} / {fem}";
                            return display;
                        }
                        
                        
                        var currentSetTitle = titleSheet.GetRow((uint)title.ConditionParam0);
                        var titleDisplay = GetDisplayTitle(currentSetTitle);
                        ImGui.SameLine();
                        if (ImGui.GetContentRegionAvail().X < 180 * ImGuiHelpers.GlobalScale) ImGui.NewLine();
                        
                        ImGui.SetNextItemWidth(ImGui.GetContentRegionAvail().X - 45 * ImGuiHelpers.GlobalScale);
                        if (ImGui.BeginCombo("##conditionGearset", $"{titleDisplay}", ImGuiComboFlags.HeightLargest)) {

                            if (ImGui.IsWindowAppearing()) {
                                gameTitleSearch = string.Empty;
                                ImGui.SetKeyboardFocusHere();
                            }
                            
                            ImGui.SetNextItemWidth(-1);
                            ImGui.InputTextWithHint("##gameTitleSearch", Loc.T("Search..."), ref gameTitleSearch, 50);
                            
                            if (ImGui.BeginChild("gameTitleScroll", new Vector2(ImGui.GetItemRectSize().X, 250 * ImGuiHelpers.GlobalScale))) {
                                foreach (var (row, display) in titleSheet.Select(t => ((int)t.RowId, GetDisplayTitle(t))).Where(t => string.IsNullOrWhiteSpace(gameTitleSearch) || t.Item2.Contains(gameTitleSearch, StringComparison.InvariantCultureIgnoreCase)).OrderBy(t => t.Item1 == 0 ? 0 : 1).ThenBy(t => t.Item2, StringComparer.OrdinalIgnoreCase)) {
                                    if (string.IsNullOrWhiteSpace(display)) continue;
                                    using (ImRaii.PushColor(ImGuiCol.Text, ImGui.GetColorU32(ImGuiCol.TextDisabled), row == 0)) {
                                        if (ImGui.Selectable( $"{display}##title_{row}", row == title.ConditionParam0)) {
                                            title.ConditionParam0 = row;
                                            ImGui.CloseCurrentPopup();
                                        }
                                    }
                                    
                                    if (ImGui.IsWindowAppearing() && row == title.ConditionParam0) ImGui.SetScrollHereY(0.5f);
                                } 
                            }
                            ImGui.EndChild();
                            ImGui.EndCombo();
                        }
                        
                        ImGui.SameLine();
                        using (ImRaii.Disabled(activeCharacter == null)) {
                            using (ImRaii.PushFont(UiBuilder.IconFont)) {
                                if (ImGui.Button($"{(char)FontAwesomeIcon.PersonBurst}", new Vector2(ImGui.GetContentRegionAvail().X, ImGui.GetItemRectSize().Y)) && activeCharacter is IPlayerCharacter activePlayerCharacter) {
                                    unsafe {
                                        var c = (FFXIVClientStructs.FFXIV.Client.Game.Character.Character*)activePlayerCharacter.Address;
                                        title.ConditionParam0 = c->CharacterData.TitleId;
                                    }
                                }
                            }

                            if (ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled)) {
                                ImGui.BeginTooltip();
                                ImGui.Text(Loc.T("Set to current title"));

                                if (activeCharacter is IPlayerCharacter activePlayerCharacter) {
                                    unsafe {
                                        var c = (FFXIVClientStructs.FFXIV.Client.Game.Character.Character*)activePlayerCharacter.Address;

                                        var activeTitle = titleSheet.GetRow(c->CharacterData.TitleId);
                                        
                                        ImGui.Text($"\t{GetDisplayTitle(activeTitle)}\t");
                                    }
                                    
                                } else {
                                    ImGui.TextDisabled(Loc.T("Player not visible"));
                                }
                                
                                ImGui.EndTooltip();
                            }
                        }
                            
                        break;
                    }
                    case TitleConditionType.Location: {
                        title.LocationCondition ??= new LocationCondition();

                        var currentLocation = title.LocationCondition.TerritoryType == 0 ? null : PluginService.Data.GetExcelSheet<TerritoryType>().GetRowOrDefault(title.LocationCondition.TerritoryType);
                        ImGui.SameLine();
                        if (ImGui.GetContentRegionAvail().X < 180 * ImGuiHelpers.GlobalScale) ImGui.NewLine();


                        ImGui.SetNextItemWidth(ImGui.GetContentRegionAvail().X - 45 * ImGuiHelpers.GlobalScale);
                        var previewName = new StringBuilder();
                        previewName.Append(currentLocation?.PlaceName.ValueNullable?.Name.ExtractText() ?? Loc.T("Select Location"));
                        if (title.LocationCondition.ShouldSerializeWard()) {
                            previewName.Append(" (");
                            if (title.LocationCondition.World != null) {
                                var world = PluginService.Data.GetExcelSheet<World>().GetRowOrDefault(title.LocationCondition.World.Value);
                                if (world != null) {
                                    previewName.Append($"{world.Value.Name.ExtractText()}, ");
                                }
                            }
                            
                            if (title.LocationCondition.Ward == null) {
                                previewName.Append(Loc.T("Any Ward"));
                            } else {
                                previewName.Append($"w{title.LocationCondition.Ward + 1}");
                            }

                            if (title.LocationCondition.ShouldSerializePlot() && title.LocationCondition.Plot != null) {
                                if (title.LocationCondition.IsApartment()) {
                                    previewName.Append(title.LocationCondition.Plot == -126 ? Loc.T("Sub") : Loc.T("Main"));
                                } else {
                                    previewName.Append($"p{title.LocationCondition.Plot + 1}");
                                }
                                
                                if (title.LocationCondition.ShouldSerializeRoom() && title.LocationCondition.Room != null) {
                                    previewName.Append($"r{title.LocationCondition.Room}");
                                }
                            }
                            
                            previewName.Append(')');
                        }
                        
                        if (ImGui.BeginCombo("##locationTerritoryType", previewName.ToString(), ImGuiComboFlags.HeightLargest)) {
                            if (title.LocationCondition.ShouldSerializeWard()) {
                                var world = title.LocationCondition.World == null ? null : PluginService.Data.GetExcelSheet<World>().GetRowOrDefault(title.LocationCondition.World.Value);
                                using (ImRaii.PushColor(ImGuiCol.Border, ImGui.GetColorU32(ImGuiCol.NavHighlight)))
                                using (ImRaii.PushStyle(ImGuiStyleVar.PopupBorderSize, 2)) {
                                    if (ImGui.BeginCombo(Loc.T("World"), world?.Name.ExtractText() ?? Loc.T("Any World"))) {
                                        foreach (var w in PluginService.Data.GetExcelSheet<World>().Where(w => w.IsPlayerWorld()).OrderBy(w => w.Name.ExtractText())) {
                                            if (ImGui.Selectable(w.Name.ExtractText())) {
                                                title.LocationCondition.World = w.RowId;
                                            }
                                        }
                                    
                                        ImGui.EndCombo();
                                    }
                                }

                                var ward = title.LocationCondition.Ward ?? -1;
                                if (ImGui.SliderInt(Loc.T("Ward"), ref ward, -1, 29, ward == -1 ? Loc.T("Any Ward") : Loc.F("Ward {0}", ward + 1), ImGuiSliderFlags.AlwaysClamp | ImGuiSliderFlags.NoInput)) {
                                    title.LocationCondition.Ward = ward < 0 ? null : ward;
                                }
                                
                                if (title.LocationCondition.ShouldSerializePlot()) {
                                    if (title.LocationCondition.IsApartment()) {
                                        var div = title.LocationCondition.Plot switch {
                                            -126 => 2,
                                            -127 => 1,
                                            _ => 0
                                        };
                                        if (ImGui.SliderInt(Loc.T("Division"), ref div, 0, 2, div switch {
                                                1 => Loc.T("Main Division"),
                                                2 => Loc.T("Sub Division"),
                                                _ => Loc.T("All Divisions")
                                            }, ImGuiSliderFlags.AlwaysClamp | ImGuiSliderFlags.NoInput)) {
                                            title.LocationCondition.Plot = div switch {
                                                1 => -127,
                                                2 => -126,
                                                _ => null
                                            };
                                        }
                                    } else {
                                        var plot = title.LocationCondition.Plot ?? -1;
                                        if (ImGui.SliderInt(Loc.T("Plot"), ref plot, -1, 59, plot == -1 ? Loc.T("Any Plot") : Loc.F("Plot {0}", plot + 1))) {
                                            title.LocationCondition.Plot = plot < 0 ? null : plot;
                                        }
                                    }
                                    
                                    if (title.LocationCondition.ShouldSerializeRoom()) {
                                        var room = title.LocationCondition.Room ?? 0;
                                        if (ImGui.SliderInt(Loc.T("Room"), ref room, 0, title.LocationCondition.IsApartment() ? 90 : 512, room == 0 ? Loc.T("Any Room") : Loc.F("Room {0}", room), ImGuiSliderFlags.AlwaysClamp | ImGuiSliderFlags.NoInput)) {
                                            title.LocationCondition.Room = room <= 0 ? null : room;
                                        }
                                    }
                                }

                                ImGui.Separator();
                            }

                            if (ImGui.IsWindowAppearing()) {
                                locationSearch = string.Empty;
                                ImGui.SetKeyboardFocusHere();
                            }

                            ImGui.SetNextItemWidth(ImGui.GetContentRegionAvail().X);
                            ImGui.InputText("##locationSearch", ref locationSearch, 100);
                            if (ImGui.BeginChild("locationScroll", new Vector2(ImGui.GetContentRegionAvail().X, 250 * ImGuiHelpers.GlobalScale))) {
                                foreach (var location in ListCache.TerritoryTypeNames.Value) {
                                    if (!locationSearch.IsNullOrWhitespace() && !location.name.Contains(locationSearch, StringComparison.InvariantCultureIgnoreCase)) continue;
                                    if (ImGui.Selectable($"{location.name}##{location.territoryTypeId}", title.LocationCondition.TerritoryType == location.territoryTypeId)) {
                                        title.LocationCondition.TerritoryType = location.territoryTypeId;
                                        if (!title.LocationCondition.ShouldSerializeWard()) title.LocationCondition.Ward = null;
                                        if (!title.LocationCondition.ShouldSerializePlot()) title.LocationCondition.Plot = null;
                                        if (title.LocationCondition.IsApartment() && title.LocationCondition.Plot is not (-126 or -127)) title.LocationCondition.Plot = null;
                                        if (!title.LocationCondition.IsApartment() && title.LocationCondition.Plot is < 0 or > 59) title.LocationCondition.Plot = null;
                                        if (!title.LocationCondition.ShouldSerializeRoom()) title.LocationCondition.Room = null;
                                    }
                                    ImGui.SameLine();
                                    ImGui.SetCursorPosX(ImGui.GetCursorPosX() + ImGui.GetContentRegionAvail().X - ImGui.CalcTextSize($"[{location.territoryTypeId}]").X);
                                    ImGui.TextDisabled($"[{location.territoryTypeId}]");
                                }
                            }
                            ImGui.EndChild();
                            
                            ImGui.EndCombo();
                        }
                        
                        ImGui.SameLine();
                        using (ImRaii.Disabled(!PluginService.ClientState.IsLoggedIn)) {
                            using (ImRaii.PushFont(UiBuilder.IconFont)) {
                                if (ImGui.Button($"{(char)FontAwesomeIcon.MapMarked}", new Vector2(ImGui.GetContentRegionAvail().X, ImGui.GetItemRectSize().Y)) && PluginService.ClientState.IsLoggedIn) {
                                    title.LocationCondition.TerritoryType = PluginService.ClientState.TerritoryType;
                                    unsafe {
                                        title.LocationCondition.Ward = title.LocationCondition.ShouldSerializeWard() ? HousingManager.Instance()->GetCurrentWard() : null;
                                        title.LocationCondition.Plot = title.LocationCondition.ShouldSerializePlot() ? HousingManager.Instance()->GetCurrentPlot() : null;
                                        if (title.LocationCondition.Plot is < 0) title.LocationCondition.Plot = null;
                                        title.LocationCondition.Room = title.LocationCondition.ShouldSerializeRoom() ? HousingManager.Instance()->GetCurrentRoom() : null;
                                        title.LocationCondition.World = title.LocationCondition.ShouldSerializeWorld() ? PluginService.Objects.LocalPlayer?.CurrentWorld.RowId ?? null : null;
                                    }
                                }
                            }

                            if (ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled)) {
                                ImGui.BeginTooltip();
                                ImGui.Text(Loc.T("Set to current location"));
                                ImGui.EndTooltip();
                            }
                        }
                        
                        break;
                    }
                        
                }

                ImGui.PopID();
            }

            if (deleteIndex >= 0) {
                characterConfig.CustomTitles.RemoveAt(deleteIndex);
                modified = true;
            } else if (moveUp > 0) {
                var move = characterConfig.CustomTitles[moveUp];
                characterConfig.CustomTitles.RemoveAt(moveUp);
                characterConfig.CustomTitles.Insert(moveUp - 1, move);
                modified = true;
            }
            
            ImGui.PushID($"title_default");
            // Default Title
            ImGui.TableNextRow();
            ImGui.TableNextColumn();
            ImGui.PushStyleVar(ImGuiStyleVar.ItemSpacing, Vector2.One);
            
            ImGui.PushFont(UiBuilder.IconFont);
            if (ImGui.Button($"{(char)FontAwesomeIcon.Plus}##add", new Vector2(checkboxSize))) {
                characterConfig.CustomTitles.Add(new CustomTitle());
                modified = true;
            }
            
            ImGui.PopFont();
            
            ImGui.SameLine();
            ImGui.Dummy(new Vector2(checkboxSize));
            ImGui.SameLine();
            ImGui.Dummy(new Vector2(checkboxSize));
            ImGui.SameLine();
            ImGui.PopStyleVar();
            modified |= ImGui.Checkbox("##enable", ref characterConfig.DefaultTitle.Enabled);
            
            checkboxSize = ImGui.GetItemRectSize().X;
            
            
            if (ImGui.IsItemHovered()) {
                ImGui.BeginTooltip();
                ImGui.Text(Loc.T("Toggle this title"));
                ImGui.Spacing();
                ImGui.TextDisabled(Loc.T("Right click to copy toggle command."));
#if DEBUG
                ImGui.TextDisabled($"{characterConfig.DefaultTitle.GetUniqueId(characterConfig)}");
#endif
                ImGui.EndTooltip();
            }
            if (ImGui.IsItemClicked(ImGuiMouseButton.Right)) {
                ImGui.SetClipboardText($"/honorific title toggle {characterConfig.DefaultTitle.UniqueId}");
            }
            
            DrawTitleCommon(characterConfig.DefaultTitle, ref modified);
            
            ImGui.TextDisabled(Loc.T("Default Title"));
            
            ImGui.PopID();
            
            ImGui.EndTable();
        }

        
        
        // For some reason separators are broken here... I'll just draw my own
        ImGui.GetWindowDrawList().AddLine(ImGui.GetCursorScreenPos(), ImGui.GetCursorScreenPos() + ImGui.GetContentRegionAvail() * Vector2.UnitX, ImGui.GetColorU32(ImGuiCol.Separator));
        ImGui.Spacing();
        
        ImGui.Checkbox(Loc.T("Use Random Titles"), ref characterConfig.UseRandom);
        ImGui.SameLine();

        
        using (ImRaii.PushFont(UiBuilder.IconFont)) {
            ImGui.Text($"{(char)FontAwesomeIcon.InfoCircle}");
        }

        if (ImGui.IsItemHovered()) {
            ImGui.BeginTooltip();
            ImGui.Text(Loc.T("Using random titles allows your title to be picked from all titles that currently meet their conditions."));
            
            ImGui.Text(Loc.T("The selected random title will be locked in until its condition is no longer met, allowing another title to be picked."));
            using (ImRaii.PushStyle(ImGuiStyleVar.ItemSpacing, Vector2.Zero)) {
                ImGui.Text(Loc.T("Using the '"));
                ImGui.SameLine();
                ImGui.TextColored(ImGuiColors.DalamudViolet, Loc.T("Next Random"));
                ImGui.SameLine();
                ImGui.Text(Loc.T("' button or command '"));
                ImGui.SameLine();
                ImGui.TextColored(ImGuiColors.DalamudViolet, "/honorific random");
                ImGui.SameLine();
                ImGui.Text(Loc.T("' will force it to pick a new random title."));
            }
           
            ImGui.TextDisabled(Loc.T("Note: The default title will never be included in the random title selection."));
            ImGui.EndTooltip();
        }
        
        if (characterConfig is { UseRandom: true, ActiveTitle: not null }) {
            ImGui.SameLine();
            if (ImGui.Button(Loc.T("Next Random"))) characterConfig.ActiveTitle = null;
        }

        if (characterConfig.UseRandom) {
            using (ImRaii.PushIndent()) {
                ImGui.Checkbox(Loc.T("Select a new random title on zone change"), ref characterConfig.RandomOnZoneChange);
            }
        }
        
        if (activeCharacter != null && Plugin.DisplayedTitles.TryGetValue(activeCharacter.GameObjectId, out var displayedTitle)) {
            ImGui.Separator();
            ImGui.Text(Loc.T("Current Title: "));
            ImGui.SameLine();
            if (displayedTitle.Visible && activeCharacter is IPlayerCharacter pc) {
                ImGuiHelpers.SeStringWrapped(displayedTitle.Title.Encode(), new SeStringDrawParams { Color = 0xFFFFFFFF, WrapWidth = float.MaxValue, Font = UiBuilder.DefaultFont, FontSize = UiBuilder.DefaultFontSizePx});
                if (plugin.TryGetTitle(pc, out var activeTitle) && activeTitle != null) {
                    var expectedTitle = activeTitle.ToSeString(activeTitle.IsOriginal || !config.DisableQuotes, config.ShowColoredTitles, config.EnableAnimation);
                    if (!displayedTitle.Title.IsSameAs(expectedTitle, out _)) {
                        if (delayError.ElapsedMilliseconds > 1000) {
                            ImGui.Text(Loc.T("Expected Title:"));
                            ImGui.SameLine();
                            ImGuiHelpers.SeStringWrapped(expectedTitle.Encode(), new SeStringDrawParams { Color = 0xFFFFFFFF, WrapWidth = float.MaxValue, Font = UiBuilder.DefaultFont, FontSize = UiBuilder.DefaultFontSizePx});
                        
                        
                            ImGui.TextColored(ImGuiColors.DalamudRed, Loc.T("Honorific appears to be failing to set this characters title."));
                            ImGui.Text(Loc.T("If this is unexpected, please check the following:"));
                            using (ImRaii.PushIndent()) {
                                if (PluginService.PluginInterface.InstalledPlugins.Any(p => p is { IsLoaded: true, InternalName: "PlayerTags" })) {
                                    ImGui.Text(Loc.T(" - PlayerTags configuration may be set to override titles."));
                                    ImGui.SameLine();
                                    ImGuiComponents.HelpMarker(Loc.T("PlayerTags is another plugin known to cause issues with certain configurations and has been detected as installed.\n\nIt is possible to configure PlayerTags in a way that does not conflict with Honorific."));
                                }
                                
                                ImGui.Text(Loc.T(" - Another plugin may be setting the title causing a conflict."));
                                
                            }
                        }
                    } else {
                        delayError.Restart();
                    }
                } else {
                    delayError.Restart();
                }
                
            } else {
                if (delayError.ElapsedMilliseconds > 1000) {
                    ImGui.TextColored(ImGuiColors.DalamudYellow, Loc.T("Title is currently not visible."));
                    ImGui.Text(Loc.T("If this is unexpected, please check the following:"));
                    using (ImRaii.PushIndent()) {
                        if (PluginService.PluginInterface.InstalledPlugins.Any(p => p is { IsLoaded: true, InternalName: "PlayerTags" })) {
                            ImGui.Text(Loc.T(" - PlayerTags configuration may be set to hide titles."));
                            ImGui.SameLine();
                            ImGuiComponents.HelpMarker(Loc.T("PlayerTags is another plugin you have installed.\nAdjust the 'Title Visibility' options."));
                        }
                        
                        ImGui.Text(Loc.T(" - Another plugin may be hiding the title."));
                        ImGui.Text(Loc.T(" - Ensure game options are set to allow this character's title to be displayed."));
                    }
                }
            }
        }
    }

    private Vector3 editingColour = Vector3.One;
    private bool DrawColorPicker(string label, ref Vector3? color, bool showArrow = true) {
        using var group = ImRaii.Group();
        var modified = false;
        bool comboOpen;
        ImGui.SetNextItemWidth(ImGui.GetContentRegionAvail().X);
        if (color == null) {
            ImGui.PushStyleColor(ImGuiCol.FrameBg, 0xFFFFFFFF);
            ImGui.PushStyleColor(ImGuiCol.FrameBgActive, 0xFFFFFFFF);
            ImGui.PushStyleColor(ImGuiCol.FrameBgHovered, 0xFFFFFFFF);
            var p = ImGui.GetCursorScreenPos();
            var dl = ImGui.GetWindowDrawList();
            comboOpen = ImGui.BeginCombo($"##color_{ImGui.GetID(label)}", " ", ImGuiComboFlags.HeightLargest | (showArrow ? ImGuiComboFlags.None : ImGuiComboFlags.NoArrowButton));
            dl.AddLine(p, p + new Vector2(checkboxSize), 0xFF0000FF, 3f * ImGuiHelpers.GlobalScale);
            ImGui.PopStyleColor(3);
        } else {
            ImGui.PushStyleColor(ImGuiCol.FrameBg, new Vector4(color.Value, 1));
            ImGui.PushStyleColor(ImGuiCol.FrameBgActive, new Vector4(color.Value, 1));
            ImGui.PushStyleColor(ImGuiCol.FrameBgHovered, new Vector4(color.Value, 1));
            comboOpen = ImGui.BeginCombo(label, "  ", ImGuiComboFlags.HeightLargest | (showArrow ? ImGuiComboFlags.None : ImGuiComboFlags.NoArrowButton));
            ImGui.PopStyleColor(3);
        }
        
        if (comboOpen) {
            if (ImGui.IsWindowAppearing()) {
                editingColour = color ?? Vector3.One;
            }
            if (ImGui.ColorButton($"##ColorPick_clear", Vector4.One, ImGuiColorEditFlags.NoTooltip)) {
                color = null;
                modified = true;
                ImGui.CloseCurrentPopup();
            }

            if (ImGui.IsItemHovered()) {
                ImGui.SetTooltip(Loc.T("Clear selected colour"));
                ImGui.SetMouseCursor(ImGuiMouseCursor.Hand);
            }
            var dl = ImGui.GetWindowDrawList();
            dl.AddLine(ImGui.GetItemRectMin(), ImGui.GetItemRectMax(), 0xFF0000FF, 3f * ImGuiHelpers.GlobalScale);

            if (color != null) {
                ImGui.SameLine();
                if (ImGui.ColorButton($"##ColorPick_old", new Vector4(color.Value, 1), ImGuiColorEditFlags.NoTooltip)) {
                    ImGui.CloseCurrentPopup();
                }
                if (ImGui.IsItemHovered()) {
                    ImGui.SetTooltip(Loc.T("Revert to previous selection"));
                    ImGui.SetMouseCursor(ImGuiMouseCursor.Hand);
                }
            }
            
            ImGui.SameLine();
            
            if (ImGui.ColorButton(Loc.T("Confirm"), new Vector4(editingColour, 1), ImGuiColorEditFlags.NoTooltip, new Vector2(ImGui.GetContentRegionAvail().X, ImGui.GetItemRectSize().Y))) {
                color = editingColour;
                modified = true;
                ImGui.CloseCurrentPopup();
            }
            var size = ImGui.GetItemRectSize();

            if (ImGui.IsItemHovered()) {
                dl.AddRectFilled(ImGui.GetItemRectMin(), ImGui.GetItemRectMax(), 0x33333333);
                ImGui.SetMouseCursor(ImGuiMouseCursor.Hand);
            }
            
            var textSize = ImGui.CalcTextSize(Loc.T("Confirm"));
            dl.AddText(ImGui.GetItemRectMin() + size / 2 - textSize / 2, ImGui.ColorConvertFloat4ToU32(new Vector4(editingColour, 1)) ^ 0x00FFFFFF, Loc.T("Confirm"));
            ImGui.ColorPicker3($"##ColorPick", ref editingColour, ImGuiColorEditFlags.NoSidePreview | ImGuiColorEditFlags.NoSmallPreview);
            ImGui.EndCombo();
        }

        return modified;
    }

    private bool DrawGradientPicker(CustomTitle title) {
        var modified = false;
        var w = ImGui.CalcItemWidth();
        if (ImGui.BeginCombo($"##rainbowModeSelect", title.GradientColourSet == null? Loc.T("Default Glow") : "", ImGuiComboFlags.HeightLargest)) {
            

            if (ImGui.Selectable(Loc.T("Default Glow"), title.GradientColourSet == null, ImGuiSelectableFlags.DontClosePopups)) {
                ImGui.CloseCurrentPopup();
                title.RainbowMode = 0;
                title.GradientColourSet = null;
                title.GradientAnimationStyle = null;
            }

            if (ImGui.BeginTabBar("gradientAnimations")) {

                void DrawTab(GradientAnimationStyle animationStyle) {
                    
                    if (ImGui.BeginChild("gradientPicker", new Vector2(w))) {
                        for (var i = 0; i < GradientSystem.NumColourSets; i++) {
                            var style = GradientSystem.GetStyle(i, animationStyle);
                            if (style == null || style.AnimationStyle != animationStyle) continue;
                            
                            if (ImGui.Selectable($"##rainbowMode_{i}", title.GradientColourSet == i && title.GradientAnimationStyle == animationStyle, ImGuiSelectableFlags.DontClosePopups)) {
                                ImGui.CloseCurrentPopup();
                                title.GradientColourSet = style.ColourSet;
                                title.GradientAnimationStyle = style.AnimationStyle;
                            }
                            ImGui.SetCursorScreenPos(ImGui.GetItemRectMin() + ImGui.GetStyle().FramePadding);
                            var dl = ImGui.GetWindowDrawList();
                            var t = new CustomTitle() { Color = title.Color, Title = GradientSystem.GetDisplayName(style), GradientColourSet = i, GradientAnimationStyle = animationStyle};
                
                            ImGuiHelpers.SeStringWrapped(t.ToSeString(false, animate: config.EnableAnimation).Encode(), new SeStringDrawParams { Color = 0xFFFFFFFF, WrapWidth = float.MaxValue, TargetDrawList = dl, Font = UiBuilder.DefaultFont, FontSize = UiBuilder.DefaultFontSizePx});
                            ImGui.NewLine();
                        }
                    }
                    ImGui.EndChild();
                    ImGui.EndTabItem();
                }
                
                if (ImGui.BeginTabItem(Loc.T("Wave"))) DrawTab(GradientAnimationStyle.Wave);
                if (ImGui.BeginTabItem(Loc.T("Pulse"))) DrawTab(GradientAnimationStyle.Pulse);
                if (ImGui.BeginTabItem(Loc.T("Static"))) DrawTab(GradientAnimationStyle.Static);
                
                ImGui.EndTabBar();
            }
            
            ImGui.EndCombo();
        }

        if (title.GradientColourSet != null) {
            var style = GradientSystem.GetStyle(title.GradientColourSet.Value, title.GradientAnimationStyle);
            var rainbowModeTitle = new CustomTitle() { Color = title.Color, GradientAnimationStyle = title.GradientAnimationStyle, GradientColourSet = title.GradientColourSet, Title = style != null ? GradientSystem.GetDisplayName(style) : Loc.T("Invalid Style") };
            ImGui.SetCursorScreenPos(ImGui.GetItemRectMin() + ImGui.GetStyle().FramePadding);
                
            ImGuiHelpers.SeStringWrapped(rainbowModeTitle.ToSeString(false, config.EnableAnimation).Encode(), new SeStringDrawParams { Color = 0xFFFFFFFF, WrapWidth = float.MaxValue, TargetDrawList = ImGui.GetWindowDrawList(), Font = UiBuilder.DefaultFont, FontSize = UiBuilder.DefaultFontSizePx});
        }

        return modified;
    }
    
    private bool DrawGlowPicker(string label, CustomTitle title, ref Vector3? color, bool showArrow = true) {
        using var group = ImRaii.Group();
        var modified = false;
        bool comboOpen;
        ImGui.SetNextItemWidth(ImGui.GetContentRegionAvail().X);
        if (title.GradientColourSet != null) {
            
            var style = GradientSystem.GetStyle(title.GradientColourSet.Value, title.GradientAnimationStyle);
            var rainbowColor = style == null ? Vector4.One : new Vector4(GradientSystem.GetColourVec3(style, 0, 3), 1);

            ImGui.PushStyleColor(ImGuiCol.FrameBg, rainbowColor);
            ImGui.PushStyleColor(ImGuiCol.FrameBgActive, rainbowColor);
            ImGui.PushStyleColor(ImGuiCol.FrameBgHovered, rainbowColor);
            comboOpen = ImGui.BeginCombo($"##color_{ImGui.GetID(label)}", " ", ImGuiComboFlags.HeightLargest | (showArrow ? ImGuiComboFlags.None : ImGuiComboFlags.NoArrowButton));
            
            ImGui.PopStyleColor(3);
            
        } else if (color == null) {
            ImGui.PushStyleColor(ImGuiCol.FrameBg, 0xFFFFFFFF);
            ImGui.PushStyleColor(ImGuiCol.FrameBgActive, 0xFFFFFFFF);
            ImGui.PushStyleColor(ImGuiCol.FrameBgHovered, 0xFFFFFFFF);
            var p = ImGui.GetCursorScreenPos();
            var dl = ImGui.GetWindowDrawList();
            comboOpen = ImGui.BeginCombo($"##color_{ImGui.GetID(label)}", " ", ImGuiComboFlags.HeightLargest | (showArrow ? ImGuiComboFlags.None : ImGuiComboFlags.NoArrowButton));
            dl.AddLine(p, p + new Vector2(checkboxSize), 0xFF0000FF, 3f * ImGuiHelpers.GlobalScale);
            ImGui.PopStyleColor(3);
        } else {
            ImGui.PushStyleColor(ImGuiCol.FrameBg, new Vector4(color.Value, 1));
            ImGui.PushStyleColor(ImGuiCol.FrameBgActive, new Vector4(color.Value, 1));
            ImGui.PushStyleColor(ImGuiCol.FrameBgHovered, new Vector4(color.Value, 1));
            comboOpen = ImGui.BeginCombo(label, "  ", ImGuiComboFlags.HeightLargest | (showArrow ? ImGuiComboFlags.None : ImGuiComboFlags.NoArrowButton));
            ImGui.PopStyleColor(3);
        }
        
        if (comboOpen) {
            
            if (ImGui.IsWindowAppearing()) {
                editingColour = color ?? Vector3.One;
            }

            if ((title.GradientColourSet != null || config.IsSupporter)) {
                modified |= DrawGradientPicker(title);
            }
           
            
            if (title.GradientColourSet == null) {
                if (ImGui.ColorButton($"##ColorPick_clear", Vector4.One, ImGuiColorEditFlags.NoTooltip)) {
                    color = null;
                    modified = true;
                    ImGui.CloseCurrentPopup();
                }

                if (ImGui.IsItemHovered()) {
                    ImGui.SetTooltip(Loc.T("Clear selected colour"));
                    ImGui.SetMouseCursor(ImGuiMouseCursor.Hand);
                }
                var dl = ImGui.GetWindowDrawList();
                dl.AddLine(ImGui.GetItemRectMin(), ImGui.GetItemRectMax(), 0xFF0000FF, 3f * ImGuiHelpers.GlobalScale);

                if (color != null) {
                    ImGui.SameLine();
                    if (ImGui.ColorButton($"##ColorPick_old", new Vector4(color.Value, 1), ImGuiColorEditFlags.NoTooltip)) {
                        ImGui.CloseCurrentPopup();
                    }
                    if (ImGui.IsItemHovered()) {
                        ImGui.SetTooltip(Loc.T("Revert to previous selection"));
                        ImGui.SetMouseCursor(ImGuiMouseCursor.Hand);
                    }
                }
                
                ImGui.SameLine();
                
                if (ImGui.ColorButton(Loc.T("Confirm"), new Vector4(editingColour, 1), ImGuiColorEditFlags.NoTooltip, new Vector2(ImGui.GetContentRegionAvail().X, ImGui.GetItemRectSize().Y))) {
                    color = editingColour;
                    modified = true;
                    ImGui.CloseCurrentPopup();
                }
                var size = ImGui.GetItemRectSize();

                if (ImGui.IsItemHovered()) {
                    dl.AddRectFilled(ImGui.GetItemRectMin(), ImGui.GetItemRectMax(), 0x33333333);
                    ImGui.SetMouseCursor(ImGuiMouseCursor.Hand);
                }
                
                var textSize = ImGui.CalcTextSize(Loc.T("Confirm"));
                dl.AddText(ImGui.GetItemRectMin() + size / 2 - textSize / 2, ImGui.ColorConvertFloat4ToU32(new Vector4(editingColour, 1)) ^ 0x00FFFFFF, Loc.T("Confirm"));
                ImGui.ColorPicker3($"##ColorPick", ref editingColour, ImGuiColorEditFlags.NoSidePreview | ImGuiColorEditFlags.NoSmallPreview);
            }

            ImGui.EndCombo();
        }

        return modified;
    }
    
    
    private void DrawTitleCommon(CustomTitle title, ref bool anyModified) {
        var modified = false;
        ImGui.TableNextColumn();
        
        if (!string.IsNullOrWhiteSpace(title.WarningMessage)) {
            using (ImRaii.PushFont(UiBuilder.IconFont)) {
                ImGui.TextColored(title.WarningColour, FontAwesomeIcon.ExclamationTriangle.ToIconString());
            }

            if (ImGui.IsItemHovered()) {
                ImGui.SetTooltip(title.WarningMessage);
            }
            
            ImGui.SameLine();
        }

        ImGui.SetNextItemWidth(ImGui.GetContentRegionAvail().X);
        using (ImRaii.PushColor(ImGuiCol.Text, 0, !title.EditorActive && config.DisplayPreviewInConfigWindow)) {
            title.Title ??= string.Empty;
            modified |= ImGui.InputText($"##title", ref title.Title, Plugin.MaxTitleLength);
            title.EditorActive = ImGui.IsItemActive();
            if (!title.EditorActive && config.DisplayPreviewInConfigWindow) {
                ImGui.SetCursorScreenPos(ImGui.GetItemRectMin() + ImGui.GetStyle().FramePadding);
                var dl = ImGui.GetWindowDrawList();
                var clipMin = ImGui.GetItemRectMin() + ImGui.GetStyle().FramePadding;
                var clipMax = ImGui.GetItemRectMax() - ImGui.GetStyle().FramePadding;
                clipMin.Y = MathF.Max(clipMin.Y, ImGui.GetWindowPos().Y);
                clipMax.Y = MathF.Min(clipMax.Y, ImGui.GetWindowPos().Y + ImGui.GetWindowHeight());
                dl.PushClipRect(clipMin, clipMax);
                ImGuiHelpers.SeStringWrapped(title.ToSeString(false, config.ShowColoredTitles, config.EnableAnimation).Encode(), new SeStringDrawParams { Color = 0xFFFFFFFF, WrapWidth = float.MaxValue, TargetDrawList = dl, Font = UiBuilder.DefaultFont, FontSize = UiBuilder.DefaultFontSizePx });
                dl.PopClipRect();
            }
        }

        ImGui.TableNextColumn();
        ImGui.SetCursorPosX(ImGui.GetCursorPosX() + ImGui.GetContentRegionAvail().X / 2 - checkboxSize / 2);
        modified |= ImGui.Checkbox($"##prefix", ref title.IsPrefix);
        checkboxSize = ImGui.GetItemRectSize().X;
        if (config.ShowColoredTitles) {
            ImGui.TableNextColumn();
            modified |= DrawColorPicker("##colour", ref title.Color);
            modified |= DragDropColourTarget(ref title.Color);
            ImGui.TableNextColumn();
            modified |= DrawGlowPicker("##glow", title, ref title.Glow); 
            modified |= DragDropColourTarget(ref title.Glow);
        }

        if (modified) {
            anyModified = true;
            title.UpdateWarning();
        }
        
        ImGui.TableNextColumn();
    }

    public bool DragDropColourTarget(ref Vector3? color) {
        if (!ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenOverlapped | ImGuiHoveredFlags.AllowWhenBlockedByPopup | ImGuiHoveredFlags.AllowWhenBlockedByActiveItem)) return false;
        if (ImGui.IsMouseDown(ImGuiMouseButton.Left) && dragging == false) {
            dragColour = color;
            dragging = true;
            return false;
        }

        if (!dragging) return false;
        if (!ImGui.IsMouseReleased(ImGuiMouseButton.Left)) return false;
        color = dragColour;
        dragging = false;
        return true;
    }

    public override void PostDraw() {
        if (!ImGui.GetIO().MouseDown[0] && dragging) {
            dragColour = null;
            dragging = false;
        }
        
        if (dragging) {
            var dl = ImGui.GetForegroundDrawList();
            var p = ImGui.GetMousePos();
            var pad = new Vector2(2) * ImGuiHelpers.GlobalScale;
            var s = new Vector2(32) * ImGuiHelpers.GlobalScale + pad * 2;
            dl.AddRectFilled(p, p + s, 0xFF000000);
            dl.AddRectFilled(p + pad, p + s - pad, ImGui.ColorConvertFloat4ToU32(new Vector4(dragColour ?? Vector3.One, 1)));
            if (dragColour == null) dl.AddLine(p, p + s, 0xFF0000FF, 3 * ImGuiHelpers.GlobalScale);
        }
        
        base.PostDraw();
    }

    public override void OnClose() {
        configModifiedStopwatch.Reset();
        PluginService.PluginInterface.SavePluginConfig(config);
        base.OnClose();
    }
}
