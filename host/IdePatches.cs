using System.Security.Cryptography;
using Android.Util;
using Mono.Cecil;
using Mono.Cecil.Cil;

namespace GmIde;


static partial class IdePatches
{
    const string Tag = "GmIde";

    public static void Apply(string ideDir)
    {
        TryPatch(ideDir, "CorePlugins.dll", "plugin-default-alc-v1", PatchPluginLoadContext);
        // TryPatch sempre parte do .original e o marcador guarda um so id: patches do
        // mesmo DLL precisam ir juntos num id so (senao um apaga o outro a cada boot).
        TryPatch(ideDir, "IDE.dll", "processhelper-sh-v1+unsafe-location-v1+local-android-options-v1+chainroot-fit-v2+platform-v1" +
                                    "+mobile-code-prefs-v1+dialog-desktop-v2+window-added-v1",
            m => PatchProcessHelperShell(m) && PatchUnsafeLocalAppData(m) && PatchLocalAndroidOptions(m) && PatchChainRootFit(m) &&
                 PatchIdePlatform(m) && PatchMobileCodePrefs(m) && PatchDialogToDesktop(m) && PatchWindowAdded(m));
        TryPatch(ideDir, "CoreResources.dll", "local-android-options-load-v1", PatchLocalAndroidOptionLoading);
        // PlatformPatches.cs: "Show in Explorer"/abrir arquivo e ffmpeg do editor de som.
        TryPatch(ideDir, "OSCore.dll", "file-explorer-v1", PatchFileExplorer);
        // Utils.dll: crash nativo (SIGSEGV) na checagem de rede quando o DNS falha.
        TryPatch(ideDir, "Utils.dll", "happy-eyeballs-empty-ips-v1", PatchHappyEyeballsDns);
        // gmpm/gmpm.dll: sem Node o GMPM responde null; o binding chama .Values sem
        // checar null e derruba a IDE na inicializacao (StartScreen/PackageManagerUI).
        TryPatch(ideDir, Path.Combine("gmpm", "gmpm.dll"), "gmpm-empty-available-packages-v1",
            PatchGmpmEmptyAvailablePackages);
        TryPatch(ideDir, "Audio.dll", "ffmpeg-path-v1", PatchAudioFfmpeg);
        TryPatch(ideDir, "CodeDiagnostics.dll", "feather-dock-v1", PatchFeatherDock);
        TryPatch(ideDir, "SettingsEditor.dll", "gameoptions-floating-v2", PatchGameOptionsFloating);
        ApplyBuildPatches(ideDir); // implementado em outro arquivo (Build/Run)
    }

    // Implementacao opcional em outro arquivo (ex.: BuildPatches.cs).
    static partial void ApplyBuildPatches(string ideDir);

    // Utils.dll: YoYoStudio.Core.Utils.HttpUtil+HappyEyeballsHttp.GetIpsForHost (state
    // machine <GetIpsForHost>d__5). Quando o DNS falha (aparelho offline, sem rede ou
    // hostname nao resolvivel), o catch grava "Error in GetIpsForHost. (Error: ...)" e
    // devolve null. O chamador OnConnect faz "ldlen" nesse array sem checar null, o que
    // estoura SIGSEGV no .NET TP Worker (log gmhost-crash, fault addr 0x18) em vez de
    // NullReferenceException. Trocamos o null por um IPAddress[] vazio: OnConnect cai no
    // throw normal "Host X resolved to no IPs!" e a requisicao HTTP falha sem derrubar a IDE.
    static bool PatchHappyEyeballsDns(ModuleDefinition module)
    {
        var state = module.GetTypes().FirstOrDefault(t =>
            t.Name == "<GetIpsForHost>d__5" && t.DeclaringType?.Name == "HappyEyeballsHttp");
        var moveNext = state?.Methods.FirstOrDefault(m => m.Name == "MoveNext" && m.HasBody);
        if (moveNext?.Body == null) { Log.Error(Tag, "Patch HappyEyeballs: <GetIpsForHost>d__5.MoveNext nao encontrado"); return false; }

        var ip = module.GetTypeReferences().FirstOrDefault(t => t.FullName == "System.Net.IPAddress");
        if (ip == null) { Log.Error(Tag, "Patch HappyEyeballs: TypeRef System.Net.IPAddress nao encontrado"); return false; }

        var ins = moveNext.Body.Instructions.ToList();
        int at = ins.FindIndex(i => i.OpCode == OpCodes.Ldstr && Equals(i.Operand, "Error in GetIpsForHost. (Error: "));
        if (at < 0) { Log.Error(Tag, "Patch HappyEyeballs: ldstr do log de erro nao encontrado"); return false; }

        // Depois do log vem: ldnull ; stloc (resultado) ; leave (para SetResult).
        Instruction? ldnull = null;
        for (int i = at; i + 2 < ins.Count; i++)
        {
            if (ins[i].OpCode != OpCodes.Ldnull) continue;
            if (!ins[i + 1].OpCode.Code.ToString().StartsWith("Stloc", StringComparison.Ordinal)) continue;
            if (!ins[i + 2].OpCode.Code.ToString().StartsWith("Leave", StringComparison.Ordinal)) continue;
            ldnull = ins[i];
            break;
        }
        if (ldnull == null) { Log.Error(Tag, "Patch HappyEyeballs: \"ldnull; stloc; leave\" nao encontrado"); return false; }

        ldnull.OpCode = OpCodes.Ldc_I4_0;
        ldnull.Operand = null;
        moveNext.Body.GetILProcessor().InsertAfter(ldnull, Instruction.Create(OpCodes.Newarr, ip));
        return true;
    }

    // gmpm.Program.GetAvailablePackages (state machine <GetAvailablePackages>d__68) devolve
    // null quando currentClient == null (GMPM precisa do Node, que nao roda no Android).
    // GmpmBindings.<GetAvailablePackages>d__5 faz GetResult().get_Values sem checar null,
    // o que vira SIGSEGV fault addr 0x0 no .NET TP Worker durante StartScreen/PackageManagerUI
    // ("No client set for GMPM..." logo antes). Trocamos o null por um Dictionary<string,string>
    // vazio: .Values fica vazio, FromJson nao roda e a IDE continua.
    static bool PatchGmpmEmptyAvailablePackages(ModuleDefinition module)
    {
        var state = module.GetTypes().FirstOrDefault(t =>
            t.Name == "<GetAvailablePackages>d__68" && t.DeclaringType?.Name == "Program");
        var moveNext = state?.Methods.FirstOrDefault(m => m.Name == "MoveNext" && m.HasBody);
        if (moveNext?.Body == null) { Log.Error(Tag, "Patch GMPM packages: <GetAvailablePackages>d__68.MoveNext nao encontrado"); return false; }

        var ins = moveNext.Body.Instructions.ToList();
        int at = ins.FindIndex(i => i.OpCode == OpCodes.Ldstr &&
            Equals(i.Operand, "No client set for GMPM. Make sure gmpm is initialised with a backend"));
        if (at < 0) { Log.Error(Tag, "Patch GMPM packages: ldstr do aviso nao encontrado"); return false; }

        // Depois do log vem: ldnull ; stloc (resultado) ; leave (para SetResult).
        Instruction? ldnull = null;
        for (int i = at; i + 2 < ins.Count; i++)
        {
            if (ins[i].OpCode != OpCodes.Ldnull) continue;
            if (!ins[i + 1].OpCode.Code.ToString().StartsWith("Stloc", StringComparison.Ordinal)) continue;
            if (!ins[i + 2].OpCode.Code.ToString().StartsWith("Leave", StringComparison.Ordinal)) continue;
            ldnull = ins[i];
            break;
        }
        if (ldnull == null) { Log.Error(Tag, "Patch GMPM packages: \"ldnull; stloc; leave\" nao encontrado"); return false; }

        var dictRef = module.GetTypeReferences().FirstOrDefault(t => t.FullName == "System.Collections.Generic.Dictionary`2");
        if (dictRef == null) { Log.Error(Tag, "Patch GMPM packages: TypeRef Dictionary`2 nao encontrado"); return false; }

        var dictType = new GenericInstanceType(dictRef);
        dictType.GenericArguments.Add(module.TypeSystem.String);
        dictType.GenericArguments.Add(module.TypeSystem.String);
        var ctor = new MethodReference(".ctor", module.TypeSystem.Void, dictType) { HasThis = true };

        ldnull.OpCode = OpCodes.Newobj;
        ldnull.Operand = ctor;
        return true;
    }

    // B1 (docs/pinvoke-audit.md 4.3): PluginLoadContext cria um
    // AssemblyDependencyResolver, que no Mono android-arm64 lanca
    // PlatformNotSupportedException; com isso ~96 plugins (IDE, OSCore...) nao
    // carregam. Em CorePlugins.PluginLoading.LoadRequiredAssemblies troca
    //     newobj PluginLoadContext::.ctor(string)
    // por
    //     pop ; call AssemblyLoadContext::get_Default()
    // A variavel destino e tipada AssemblyLoadContext e o resto do metodo ja
    // trata Default (nao chama Unload). Efeito colateral: plugins nao sao
    // descarregaveis (so importa ao atualizar plugins com a IDE aberta).
    static bool PatchPluginLoadContext(ModuleDefinition module)
    {
        var type = module.GetType("CorePlugins.PluginLoading");
        var method = type?.Methods.FirstOrDefault(m => m.Name == "LoadRequiredAssemblies");
        if (method?.Body == null) { Log.Error(Tag, "Patch CorePlugins: metodo nao encontrado"); return false; }

        var ins = method.Body.Instructions;
        var getDefault = ins.Select(i => i.Operand).OfType<MethodReference>()
            .FirstOrDefault(m => m.Name == "get_Default" && m.DeclaringType.Name == "AssemblyLoadContext");
        var ctor = ins.FirstOrDefault(i => i.OpCode == OpCodes.Newobj &&
            i.Operand is MethodReference m && m.DeclaringType.Name == "PluginLoadContext");
        if (getDefault == null || ctor == null) { Log.Error(Tag, "Patch CorePlugins: IL inesperado"); return false; }

        var il = method.Body.GetILProcessor();
        // Reaproveita a mesma instrucao (mantem alvos de branch/try) virando pop.
        ctor.OpCode = OpCodes.Pop;
        ctor.Operand = null;
        il.InsertAfter(ctor, il.Create(OpCodes.Call, getDefault));
        return true;
    }

    // YoYoStudio.Utils.ProcessHelper.GetProcessCount (usado em IDE.Run para contar
    // instancias) roda "/bin/bash -c 'ps -A | grep ...'" fora do Windows. O Android
    // nao tem /bin/bash e a excecao derruba o IDE.Run. Troca so o caminho do shell
    // por /system/bin/sh (o toybox do Android tem ps e grep).
    static bool PatchProcessHelperShell(ModuleDefinition module)
    {
        var type = module.GetType("YoYoStudio.Utils.ProcessHelper");
        var method = type?.Methods.FirstOrDefault(m => m.Name == "GetProcessCount");
        var ins = method?.Body?.Instructions.FirstOrDefault(i => i.OpCode == OpCodes.Ldstr && (string)i.Operand == "/bin/bash");
        if (ins == null) { Log.Error(Tag, "Patch ProcessHelper: ldstr \"/bin/bash\" nao encontrado"); return false; }
        ins.Operand = "/system/bin/sh";
        return true;
    }

    // Aviso "The location you have chosen is unsafe" ao criar qualquer projeto.
    // YoYoStudio.Utils.ProjectPathHelper.CheckProjectSaveLocation pergunta se o caminho
    // completo do .yyp comeca (StartsWith) com algum item de GetBadProjectPaths(): pasta
    // do exe, TEMP, Windows, ApplicationData, CommonApplicationData, LocalApplicationData,
    // InternetCache, Recent e as macros system/cache/temp. No Mono android-arm64
    // (System.Private.CoreLib 8.0, Environment.GetFolderPathCore), LocalApplicationData
    // devolve o proprio $HOME (ignora XDG_DATA_HOME), e $HOME e .../files/home, onde fica
    // GameMakerProjects. Todo projeto em $HOME vira "inseguro".
    // No Linux de desktop LocalApplicationData = $XDG_DATA_HOME; o Launcher define
    // XDG_DATA_HOME = $HOME/.local/share. So nesse item troca
    //     ldc.i4.s 28 (LocalApplicationData) ; call Environment::GetFolderPath(SpecialFolder)
    // por
    //     ldstr "XDG_DATA_HOME"              ; call Environment::GetEnvironmentVariable(string)
    // O resto da lista (system_directory, caches, temp, pasta da IDE, .config) continua
    // valendo, e o aviso de OneDrive/Dropbox tambem.
    static bool PatchUnsafeLocalAppData(ModuleDefinition module)
    {
        var type = module.GetType("YoYoStudio.Utils.ProjectPathHelper");
        var method = type?.Methods.FirstOrDefault(m => m.Name == "GetBadProjectPaths");
        if (method?.Body == null) { Log.Error(Tag, "Patch UnsafeLocation: GetBadProjectPaths nao encontrado"); return false; }

        const int LocalApplicationData = 28; // Environment.SpecialFolder.LocalApplicationData
        var ins = method.Body.Instructions;
        for (int i = 0; i + 1 < ins.Count; i++)
        {
            if (ins[i + 1].OpCode != OpCodes.Call || ins[i + 1].Operand is not MethodReference gfp ||
                gfp.Name != "GetFolderPath" || gfp.DeclaringType.FullName != "System.Environment" ||
                gfp.Parameters.Count != 1)
                continue;
            var ld = ins[i];
            int? value = ld.OpCode.Code switch
            {
                Code.Ldc_I4_S => (sbyte)ld.Operand,
                Code.Ldc_I4 => (int)ld.Operand,
                _ => null,
            };
            if (value != LocalApplicationData) continue;

            // Mesmo assembly de referencia que o GetFolderPath original (System.Runtime).
            var getEnv = new MethodReference("GetEnvironmentVariable", module.TypeSystem.String, gfp.DeclaringType)
            {
                HasThis = false,
            };
            getEnv.Parameters.Add(new ParameterDefinition(module.TypeSystem.String));

            ld.OpCode = OpCodes.Ldstr;
            ld.Operand = "XDG_DATA_HOME";
            ins[i + 1].Operand = getEnv;
            return true;
        }
        Log.Error(Tag, "Patch UnsafeLocation: GetFolderPath(LocalApplicationData) nao encontrado");
        return false;
    }

    // Janelas do workspace com tamanho de desktop (MobileWindows.cs): no fim de
    // WindowManager.AddChainRoot(GUIBase, TabItem), antes de cada ret, chama
    // MobileWindows.OnChainRootAdded(_root).
    static bool PatchChainRootFit(ModuleDefinition module)
    {
        var wm = module.GetType("YoYoStudio.GUI.WindowManager");
        var add = wm?.Methods.SingleOrDefault(m => m.Name == "AddChainRoot" && m.Parameters.Count == 2 &&
            m.Parameters[0].ParameterType.FullName == "YoYoStudio.GUI.GUIBase" && m.HasBody);
        if (add == null) { Log.Error(Tag, "Patch ChainRootFit: WindowManager.AddChainRoot(GUIBase, TabItem) nao encontrado"); return false; }
        var hook = module.ImportReference(typeof(MobileWindows).GetMethod(nameof(MobileWindows.OnChainRootAdded))!);
        var il = add.Body.GetILProcessor();
        int n = 0;
        foreach (var ret in add.Body.Instructions.Where(i => i.OpCode == OpCodes.Ret).ToList())
        {
            // O proprio ret vira ldarg.1: desvios que apontavam para ele continuam validos.
            ret.OpCode = OpCodes.Ldarg_1;
            ret.Operand = null;
            var call = il.Create(OpCodes.Call, hook);
            il.InsertAfter(ret, call);
            il.InsertAfter(call, il.Create(OpCodes.Ret));
            n++;
        }
        if (n == 0) { Log.Error(Tag, "Patch ChainRootFit: AddChainRoot sem ret"); return false; }
        return true;
    }

    static void TryPatch(string ideDir, string dllName, string patchId, Func<ModuleDefinition, bool> patch)
    {
        var path = Path.Combine(ideDir, dllName);
        var marker = path + ".gmide-patch";
        try
        {
            if (!File.Exists(path)) { Log.Warn(Tag, $"Patch {patchId}: {dllName} nao existe"); return; }
            if (File.Exists(marker) && File.ReadAllText(marker).StartsWith(patchId + " "))
            {
                Log.Info(Tag, $"Patch {patchId}: ja aplicado");
                return;
            }
            var original = path + ".original";
            if (!File.Exists(original)) File.Copy(path, original);
            var sha = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(original)));

            var resolver = new DefaultAssemblyResolver();
            resolver.AddSearchDirectory(ideDir);
            var dllDir = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(dllDir)) resolver.AddSearchDirectory(dllDir);
            using (var asm = AssemblyDefinition.ReadAssembly(original,
                       new ReaderParameters { AssemblyResolver = resolver, ReadingMode = ReadingMode.Immediate }))
            {
                if (!patch(asm.MainModule)) return;
                var tmp = path + ".tmp";
                asm.Write(tmp);
                File.Move(tmp, path, true);
            }
            File.WriteAllText(marker, $"{patchId} original-sha256={sha}\n");
            Log.Info(Tag, $"Patch {patchId} aplicado em {dllName}");
        }
        catch (Exception e)
        {
            Log.Error(Tag, $"Patch {patchId} em {dllName} falhou: {e}");
        }
    }
}
