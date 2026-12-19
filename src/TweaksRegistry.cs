using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Principal;
using System.ServiceProcess;
using Microsoft.Win32;

namespace OtimizadorWin11
{
    public static class TweaksRegistry
    {
        #region Privilege Helper for Protected Registry Keys (SvcHostSplitThresholdInKB)
        [DllImport("advapi32.dll", ExactSpelling = true, SetLastError = true)]
        private static extern bool OpenProcessToken(IntPtr h, int acc, ref IntPtr phtok);

        [DllImport("advapi32.dll", SetLastError = true)]
        private static extern bool LookupPrivilegeValue(string host, string name, ref long pluid);

        [DllImport("advapi32.dll", ExactSpelling = true, SetLastError = true)]
        private static extern bool AdjustTokenPrivileges(IntPtr htok, bool disall, ref TokPriv1Luid newst, int len, IntPtr prev, IntPtr relen);

        [DllImport("psapi.dll", SetLastError = true)]
        private static extern bool EmptyWorkingSet(IntPtr hProcess);

        [StructLayout(LayoutKind.Sequential, Pack = 1)]
        private struct TokPriv1Luid
        {
            public int Count;
            public long Luid;
            public int Attr;
        }

        private const int SE_PRIVILEGE_ENABLED = 0x00000002;
        private const int TOKEN_QUERY = 0x00000008;
        private const int TOKEN_ADJUST_PRIVILEGES = 0x00000020;

        private static void EnablePrivilege(string privilegeName)
        {
            try
            {
                IntPtr htok = IntPtr.Zero;
                if (!OpenProcessToken(Process.GetCurrentProcess().Handle, TOKEN_ADJUST_PRIVILEGES | TOKEN_QUERY, ref htok))
                    return;

                var tp = new TokPriv1Luid { Count = 1, Luid = 0, Attr = SE_PRIVILEGE_ENABLED };
                if (LookupPrivilegeValue(null, privilegeName, ref tp.Luid))
                {
                    AdjustTokenPrivileges(htok, false, ref tp, 0, IntPtr.Zero, IntPtr.Zero);
                }
            }
            catch { }
        }
        #endregion

        #region Helpers
        public static void RunPowerShell(string script, Action<string, string> log, string label = null, int timeoutMs = 45000)
        {
            try
            {
                string encoded = Convert.ToBase64String(System.Text.Encoding.Unicode.GetBytes(script));
                var psi = new ProcessStartInfo
                {
                    FileName = "powershell.exe",
                    Arguments = "-NoProfile -ExecutionPolicy Bypass -EncodedCommand " + encoded,
                    UseShellExecute = false,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    CreateNoWindow = true
                };

                var stdoutSb = new System.Text.StringBuilder();
                var stderrSb = new System.Text.StringBuilder();

                using (var proc = new Process { StartInfo = psi })
                {
                    proc.OutputDataReceived += (s, e) => { if (e.Data != null) stdoutSb.AppendLine(e.Data); };
                    proc.ErrorDataReceived += (s, e) => { if (e.Data != null) stderrSb.AppendLine(e.Data); };
                    proc.Start();
                    proc.BeginOutputReadLine();
                    proc.BeginErrorReadLine();

                    if (!proc.WaitForExit(timeoutMs))
                    {
                        try { proc.Kill(); } catch { }
                        log("AVISO", (label ?? "PowerShell") + ": tempo limite atingido (" + (timeoutMs / 1000) + "s), pulando para o proximo ajuste.");
                        return;
                    }
                    proc.WaitForExit();

                    string stdout = stdoutSb.ToString();
                    string stderr = stderrSb.ToString();
                    if (!string.IsNullOrWhiteSpace(stdout))
                    {
                        foreach (var line in stdout.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
                            log("INFO", line.Trim());
                    }
                    if (proc.ExitCode != 0 && !string.IsNullOrWhiteSpace(stderr))
                    {
                        log("AVISO", (label ?? "PowerShell") + ": " + stderr.Trim());
                    }
                }
            }
            catch (Exception ex)
            {
                log("ERRO", "Falha ao executar " + (label ?? "comando") + ": " + ex.Message);
            }
        }

        public static void RunCmd(string fileName, string arguments, Action<string, string> log, int timeoutMs = 25000)
        {
            try
            {
                var psi = new ProcessStartInfo
                {
                    FileName = fileName,
                    Arguments = arguments,
                    UseShellExecute = false,
                    CreateNoWindow = true
                };
                using (var proc = Process.Start(psi))
                {
                    if (!proc.WaitForExit(timeoutMs))
                    {
                        try { proc.Kill(); } catch { }
                        log("AVISO", fileName + ": tempo limite atingido, continuando.");
                    }
                }
            }
            catch (Exception ex)
            {
                log("AVISO", fileName + ": " + ex.Message);
            }
        }

        private static int GetDword(RegistryKey root, string subKey, string name, int defaultValue = -1)
        {
            try
            {
                using (var key = root.OpenSubKey(subKey, false))
                {
                    if (key == null) return defaultValue;
                    object v = key.GetValue(name);
                    return v != null ? Convert.ToInt32(v) : defaultValue;
                }
            }
            catch { return defaultValue; }
        }

        private static bool IsServiceDisabled(string svcName)
        {
            return GetDword(Registry.LocalMachine, @"SYSTEM\CurrentControlSet\Services\" + svcName, "Start", -1) == 4;
        }

        private static void DeleteRegValue(RegistryKey root, string subKey, string name)
        {
            try
            {
                using (var key = root.OpenSubKey(subKey, true))
                {
                    if (key != null) key.DeleteValue(name, false);
                }
            }
            catch { }
        }

        private static void EnableServices(string[] serviceNames, int startType, Action<string, string> log)
        {
            int count = 0;
            foreach (string svcName in serviceNames)
            {
                try
                {
                    using (var key = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Services\" + svcName, true))
                    {
                        if (key != null)
                        {
                            key.SetValue("Start", startType, RegistryValueKind.DWord);
                            count++;
                        }
                    }
                    using (var sc = new ServiceController(svcName))
                    {
                        if (sc.Status == ServiceControllerStatus.Stopped && startType == 2)
                        {
                            try { sc.Start(); } catch { }
                        }
                    }
                }
                catch { }
            }
            log("OK", string.Format("{0} servico(s) restaurado(s) para o padrao.", count));
        }

        private static bool TakeOwnershipAndGrantAdmins(RegistryKey root, string subKey)
        {
            string target = subKey;
            while (!string.IsNullOrEmpty(target))
            {
                try
                {
                    EnablePrivilege("SeTakeOwnershipPrivilege");
                    EnablePrivilege("SeRestorePrivilege");
                    var admins = new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null);
                    using (var keyOwner = root.OpenSubKey(target, RegistryKeyPermissionCheck.ReadWriteSubTree, RegistryRights.TakeOwnership))
                    {
                        if (keyOwner != null)
                        {
                            var sec = keyOwner.GetAccessControl();
                            sec.SetOwner(admins);
                            keyOwner.SetAccessControl(sec);
                            using (var keyPerm = root.OpenSubKey(target, RegistryKeyPermissionCheck.ReadWriteSubTree, RegistryRights.ChangePermissions))
                            {
                                if (keyPerm != null)
                                {
                                    var secPerm = keyPerm.GetAccessControl();
                                    secPerm.AddAccessRule(new RegistryAccessRule(admins, RegistryRights.FullControl, AccessControlType.Allow));
                                    keyPerm.SetAccessControl(secPerm);
                                    return true;
                                }
                            }
                        }
                    }
                }
                catch { }
                int lastSlash = target.LastIndexOf('\\');
                target = lastSlash > 0 ? target.Substring(0, lastSlash) : null;
            }
            return false;
        }

        private static bool SetDword(RegistryKey root, string subKey, string name, int value, Action<string, string> log, bool silentIfKernelProtected = false)
        {
            try
            {
                using (var key = root.OpenSubKey(subKey, true) ?? root.CreateSubKey(subKey))
                {
                    if (key != null)
                    {
                        key.SetValue(name, value, RegistryValueKind.DWord);
                        return true;
                    }
                }
            }
            catch (UnauthorizedAccessException)
            {
                if (TakeOwnershipAndGrantAdmins(root, subKey))
                {
                    try
                    {
                        using (var key = root.OpenSubKey(subKey, true) ?? root.CreateSubKey(subKey))
                        {
                            if (key != null)
                            {
                                key.SetValue(name, value, RegistryValueKind.DWord);
                                return true;
                            }
                        }
                    }
                    catch { }
                }
                if (!silentIfKernelProtected)
                    log("AVISO", string.Format("Registro {0}\\{1} protegido pelo sistema.", subKey, name));
            }
            catch (Exception ex)
            {
                if (!silentIfKernelProtected)
                    log("AVISO", string.Format("Registro {0}\\{1}: {2}", subKey, name, ex.Message));
            }
            return false;
        }

        private static void SetString(RegistryKey root, string subKey, string name, string value, Action<string, string> log)
        {
            try
            {
                using (var key = root.CreateSubKey(subKey, RegistryKeyPermissionCheck.ReadWriteSubTree))
                {
                    key.SetValue(name, value, RegistryValueKind.String);
                }
            }
            catch (Exception ex)
            {
                log("AVISO", string.Format("Registro {0}\\{1}: {2}", subKey, name, ex.Message));
            }
        }

        private static void DisableServices(string[] serviceNames, Action<string, string> log)
        {
            int count = 0;
            foreach (string svcName in serviceNames)
            {
                try
                {
                    using (var sc = new ServiceController(svcName))
                    {
                        var status = sc.Status;
                        if (status == ServiceControllerStatus.Running || status == ServiceControllerStatus.StartPending)
                        {
                            try
                            {
                                sc.Stop();
                                sc.WaitForStatus(ServiceControllerStatus.Stopped, TimeSpan.FromSeconds(4));
                            }
                            catch { }
                        }
                    }
                    // Set startup type to Disabled (4) via Registry + sc.exe
                    bool regOk = SetDword(Registry.LocalMachine, @"SYSTEM\CurrentControlSet\Services\" + svcName, "Start", 4, log, true);
                    RunCmd("sc.exe", "stop \"" + svcName + "\"", log, 5000);
                    RunCmd("sc.exe", "config \"" + svcName + "\" start= disabled", log, 5000);
                    if (regOk) count++;
                }
                catch { }
            }
            log("OK", string.Format("{0} servicos desativados com seguranca.", count));
        }

        private static void KillProcesses(string[] names)
        {
            foreach (string name in names)
            {
                try
                {
                    foreach (var p in Process.GetProcessesByName(name))
                    {
                        try { p.Kill(); } catch { }
                    }
                }
                catch { }
            }
        }
        #endregion

        public static void GetSvcHostHexForRam(double totalRamGb, out int kbValue, out string hexLabel, out string ramLabel)
        {
            if (totalRamGb >= 56) { kbValue = 0x4000000; hexLabel = "0x4000000"; ramLabel = "64 GB"; }
            else if (totalRamGb >= 28) { kbValue = 0x2000000; hexLabel = "0x2000000"; ramLabel = "32 GB"; }
            else if (totalRamGb >= 20) { kbValue = 0x1800000; hexLabel = "0x1800000"; ramLabel = "24 GB"; }
            else if (totalRamGb >= 14) { kbValue = 0x1000000; hexLabel = "0x1000000"; ramLabel = "16 GB"; }
            else if (totalRamGb >= 10) { kbValue = 0xc00000;  hexLabel = "0xc00000";  ramLabel = "12 GB"; }
            else if (totalRamGb >= 7)  { kbValue = 0x800000;  hexLabel = "0x800000";  ramLabel = "8 GB"; }
            else if (totalRamGb >= 5)  { kbValue = 0x600000;  hexLabel = "0x600000";  ramLabel = "6 GB"; }
            else                       { kbValue = 0x400000;  hexLabel = "0x400000";  ramLabel = "4 GB"; }
        }

        public static List<OptimizationItem> BuildAllTweaks()
        {
            var list = new List<OptimizationItem>();
            var initialSnap = SystemInfo.CaptureLiveCounters();
            int svcKb; string svcHex; string svcRam;
            GetSvcHostHexForRam(initialSnap.TotalRamGB, out svcKb, out svcHex, out svcRam);

            // ==================== 1. PROCESSOS & RAM ====================
            list.Add(new OptimizationItem
            {
                Id = "svchost_group",
                Category = TweakCategory.ProcessesAndRam,
                Title = "Agrupar processos svchost.exe (SvcHostSplitThresholdInKB)",
                Description = string.Format("O QUE FAZ: Altera SvcHostSplitThresholdInKB em HKLM\\SYSTEM\\CurrentControlSet\\Control para {0} (RAM detectada: {1:0.0} GB -> Faixa {2}). O QUE PARA: Nada; apenas agrupa servicos (Padrao: 0x380000).", svcHex, initialSnap.TotalRamGB, svcRam),
                IsRecommended = true,
                IsSelected = true,
                IsApplied = () => GetDword(Registry.LocalMachine, @"SYSTEM\CurrentControlSet\Control", "SvcHostSplitThresholdInKB", 0) > 0x380000,
                Revert = (log) =>
                {
                    SetDword(Registry.LocalMachine, @"SYSTEM\CurrentControlSet\Control", "SvcHostSplitThresholdInKB", 0x380000, log);
                    log("OK", "SvcHostSplitThresholdInKB restaurado para padrao (0x380000). Reinicie o PC.");
                },
                Execute = (log, snap) =>
                {
                    int targetKb; string hexStr; string ramStr;
                    GetSvcHostHexForRam(snap.TotalRamGB, out targetKb, out hexStr, out ramStr);
                    if (SetDword(Registry.LocalMachine, @"SYSTEM\CurrentControlSet\Control", "SvcHostSplitThresholdInKB", targetKb, log))
                        log("OK", string.Format("SvcHostSplitThresholdInKB definido para {0} ({1} | {2}). Reinicie o PC.", hexStr, ramStr, targetKb));
                }
            });

            list.Add(new OptimizationItem
            {
                Id = "svc_telemetry",
                Category = TweakCategory.ProcessesAndRam,
                Title = "Desativar servicos de telemetria e diagnostico",
                Description = "O QUE FAZ: Desativa DiagTrack, DPS, WdiServiceHost, MapsBroker, WerSvc, Fax, RetailDemo, DusmSvc, fhsvc, TrkWks, wisvc. O QUE PARA: Telemetria, envio de relatorios de erro, Fax, Mapas offline, Historico de Arquivos e Windows Insider.",
                IsRecommended = true,
                IsSelected = true,
                IsApplied = () => IsServiceDisabled("DiagTrack") && IsServiceDisabled("DPS") && IsServiceDisabled("WerSvc"),
                Revert = (log) => EnableServices(new[] { "DiagTrack", "dmwappushservice", "MapsBroker", "lfsvc", "RetailDemo", "Fax", "WbioSrvc", "WerSvc", "DPS", "WdiServiceHost", "WdiSystemHost", "TrkWks", "fhsvc", "DusmSvc", "wisvc" }, 3, log),
                Execute = (log, snap) =>
                {
                    DisableServices(new[]
                    {
                        "DiagTrack", "dmwappushservice", "MapsBroker", "lfsvc",
                        "RetailDemo", "Fax", "WbioSrvc", "WerSvc",
                        "DPS", "WdiServiceHost", "WdiSystemHost", "TrkWks",
                        "fhsvc", "DusmSvc", "wisvc"
                    }, log);
                }
            });

            list.Add(new OptimizationItem
            {
                Id = "svc_sysmain",
                Category = TweakCategory.ProcessesAndRam,
                Title = "Desativar SysMain (Superfetch) - Recomendado para SSD/NVMe",
                Description = "O QUE FAZ: Desativa o Superfetch (pre-carregamento em RAM, libera ~400-700 MB). O QUE PARA: Nada em SSD/NVMe; em HDs mecanicos antigos pode deixar a abertura de apps um pouco mais lenta.",
                IsRecommended = true,
                IsSelected = true,
                IsApplied = () => IsServiceDisabled("SysMain"),
                Revert = (log) => EnableServices(new[] { "SysMain" }, 2, log),
                Execute = (log, snap) => DisableServices(new[] { "SysMain" }, log)
            });

            list.Add(new OptimizationItem
            {
                Id = "drv_ndu",
                Category = TweakCategory.ProcessesAndRam,
                Title = "Desativar driver NDU (Previne vazamento de RAM no Pool Nao Paginado)",
                Description = "O QUE FAZ: Desativa o driver de monitoramento de dados de rede (NDU) no proximo boot. O QUE PARA: O grafico historico de 'Uso de Dados' nas Configuracoes do Windows para de registrar trafego; a internet funciona normal.",
                IsRecommended = true,
                IsSelected = true,
                IsApplied = () => IsServiceDisabled("Ndu"),
                Revert = (log) =>
                {
                    SetDword(Registry.LocalMachine, @"SYSTEM\CurrentControlSet\Services\Ndu", "Start", 2, log);
                    log("OK", "Driver NDU restaurado (Start = 2). Reinicie o PC.");
                },
                Execute = (log, snap) =>
                {
                    SetDword(Registry.LocalMachine, @"SYSTEM\CurrentControlSet\Services\Ndu", "Start", 4, log);
                    log("OK", "Driver NDU configurado para nao iniciar no proximo boot.");
                }
            });

            list.Add(new OptimizationItem
            {
                Id = "svc_legacy",
                Category = TweakCategory.ProcessesAndRam,
                Title = "Desativar servicos corporativos, sensores, camera virtual e RDP",
                Description = "O QUE FAZ: Desativa SmartCard, RemoteRegistry, TermService, TabletInputService, FrameServer, SensorService, PhoneSvc, WalletService, icssvc. O QUE PARA: Area de Trabalho Remota (RDP), Hotspot Movel, teclado virtual/caneta, sensores de rotacao e SmartCard.",
                IsRecommended = true,
                IsSelected = true,
                IsApplied = () => IsServiceDisabled("RemoteRegistry") && IsServiceDisabled("TabletInputService") && IsServiceDisabled("PhoneSvc"),
                Revert = (log) => EnableServices(new[] { "WMPNetworkSvc", "SCardSvr", "ScDeviceEnum", "SCPolicySvc", "RemoteRegistry", "TermService", "UmRdpService", "TabletInputService", "FrameServer", "SensorService", "SensrSvc", "SensorDataService", "PhoneSvc", "WalletService", "icssvc", "TapiSrv", "Browser" }, 3, log),
                Execute = (log, snap) =>
                {
                    DisableServices(new[]
                    {
                        "WMPNetworkSvc", "SCardSvr", "ScDeviceEnum", "SCPolicySvc",
                        "RemoteRegistry", "TermService", "UmRdpService", "TabletInputService",
                        "FrameServer", "SensorService", "SensrSvc", "SensorDataService",
                        "PhoneSvc", "WalletService", "icssvc", "TapiSrv", "Browser"
                    }, log);
                }
            });

            list.Add(new OptimizationItem
            {
                Id = "svc_spooler",
                Category = TweakCategory.ProcessesAndRam,
                Title = "Desativar Fila de Impressao (Spooler)",
                Description = "O QUE FAZ: Desativa o servico de impressao (Spooler). O QUE PARA: Impressoras fisicas e a impressora virtual 'Microsoft Print to PDF' param de funcionar ate reativar.",
                IsRecommended = false,
                IsSelected = false,
                IsApplied = () => IsServiceDisabled("Spooler"),
                Revert = (log) => EnableServices(new[] { "Spooler" }, 2, log),
                Execute = (log, snap) => DisableServices(new[] { "Spooler" }, log)
            });

            list.Add(new OptimizationItem
            {
                Id = "svc_wifi_bt",
                Category = TweakCategory.ProcessesAndRam,
                Title = "Desativar Wi-Fi (WlanSvc) e Bluetooth (bthserv)",
                Description = "O QUE FAZ: Desativa WlanSvc e bthserv. O QUE PARA: Todo o Wi-Fi e todo o Bluetooth do PC param de funcionar (fones, controles sem fio, etc.). Use APENAS em PC com cabo Ethernet.",
                IsRecommended = false,
                IsSelected = false,
                IsApplied = () => IsServiceDisabled("WlanSvc") && IsServiceDisabled("bthserv"),
                Revert = (log) => EnableServices(new[] { "WlanSvc", "bthserv" }, 2, log),
                Execute = (log, snap) => DisableServices(new[] { "WlanSvc", "bthserv" }, log)
            });

            list.Add(new OptimizationItem
            {
                Id = "svc_wsearch",
                Category = TweakCategory.ProcessesAndRam,
                Title = "Desativar Indexacao do Windows Search (WSearch)",
                Description = "O QUE FAZ: Para e desativa o servico WSearch. O QUE PARA: A busca por conteudo dentro de arquivos fica mais lenta e a pesquisa do Iniciar nao indexa pastas novas.",
                IsRecommended = false,
                IsSelected = false,
                IsApplied = () => IsServiceDisabled("WSearch"),
                Revert = (log) => EnableServices(new[] { "WSearch" }, 2, log),
                Execute = (log, snap) => DisableServices(new[] { "WSearch" }, log)
            });

            list.Add(new OptimizationItem
            {
                Id = "svc_tapisrv",
                Category = TweakCategory.ProcessesAndRam,
                Title = "Desativar Servico de Telefonia (TapiSrv)",
                Description = "O QUE FAZ: Para e desativa o servico TapiSrv. O QUE PARA: Suporte a modems telefonicos e discagem legada (nao afeta internet fibra/cabo/Wi-Fi).",
                IsRecommended = false,
                IsSelected = false,
                IsApplied = () => IsServiceDisabled("TapiSrv"),
                Revert = (log) => EnableServices(new[] { "TapiSrv" }, 3, log),
                Execute = (log, snap) => DisableServices(new[] { "TapiSrv" }, log)
            });

            list.Add(new OptimizationItem
            {
                Id = "svc_rdp",
                Category = TweakCategory.ProcessesAndRam,
                Title = "Desativar Area de Trabalho Remota (TermService / UmRdpService)",
                Description = "O QUE FAZ: Para e desativa TermService e UmRdpService. O QUE PARA: Outros PCs nao conseguem conectar neste computador via Area de Trabalho Remota (RDP).",
                IsRecommended = false,
                IsSelected = false,
                IsApplied = () => IsServiceDisabled("TermService"),
                Revert = (log) => EnableServices(new[] { "TermService", "UmRdpService" }, 3, log),
                Execute = (log, snap) => DisableServices(new[] { "TermService", "UmRdpService" }, log)
            });

            list.Add(new OptimizationItem
            {
                Id = "svc_wersvc",
                Category = TweakCategory.ProcessesAndRam,
                Title = "Desativar Relatorio de Erros do Windows (WerSvc)",
                Description = "O QUE FAZ: Para e desativa o servico WerSvc. O QUE PARA: O Windows para de gerar e enviar relatorios de travamentos para a Microsoft.",
                IsRecommended = false,
                IsSelected = false,
                IsApplied = () => IsServiceDisabled("WerSvc"),
                Revert = (log) => EnableServices(new[] { "WerSvc" }, 3, log),
                Execute = (log, snap) => DisableServices(new[] { "WerSvc" }, log)
            });

            list.Add(new OptimizationItem
            {
                Id = "svc_remotereg",
                Category = TweakCategory.ProcessesAndRam,
                Title = "Desativar Registro Remoto (RemoteRegistry)",
                Description = "O QUE FAZ: Para e desativa RemoteRegistry. O QUE PARA: Bloqueia acesso remoto ao Registro por outros computadores na rede (mais seguranca).",
                IsRecommended = false,
                IsSelected = false,
                IsApplied = () => IsServiceDisabled("RemoteRegistry"),
                Revert = (log) => EnableServices(new[] { "RemoteRegistry" }, 3, log),
                Execute = (log, snap) => DisableServices(new[] { "RemoteRegistry" }, log)
            });

            list.Add(new OptimizationItem
            {
                Id = "svc_biometria",
                Category = TweakCategory.ProcessesAndRam,
                Title = "Desativar Servico de Biometria do Windows (WbioSrvc)",
                Description = "O QUE FAZ: Para e desativa WbioSrvc. O QUE PARA: Leitor de impressao digital e reconhecimento facial do Windows Hello param de funcionar.",
                IsRecommended = false,
                IsSelected = false,
                IsApplied = () => IsServiceDisabled("WbioSrvc"),
                Revert = (log) => EnableServices(new[] { "WbioSrvc" }, 3, log),
                Execute = (log, snap) => DisableServices(new[] { "WbioSrvc" }, log)
            });

            list.Add(new OptimizationItem
            {
                Id = "svc_sens",
                Category = TweakCategory.ProcessesAndRam,
                Title = "Desativar Notificacao de Evento do Sistema (SENS)",
                Description = "O QUE FAZ: Para e desativa o servico SENS. O QUE PARA: Notificacoes de logon/rede para aplicativos assinantes param; use apenas se souber o que esta fazendo.",
                IsRecommended = false,
                IsExtreme = true,
                IsSelected = false,
                IsApplied = () => IsServiceDisabled("SENS"),
                Revert = (log) => EnableServices(new[] { "SENS" }, 2, log),
                Execute = (log, snap) => DisableServices(new[] { "SENS" }, log)
            });

            list.Add(new OptimizationItem
            {
                Id = "svc_bitlocker",
                Category = TweakCategory.ProcessesAndRam,
                Title = "Desativar Criptografia de Unidade de Disco BitLocker (BDESVC)",
                Description = "O QUE FAZ: Para e desativa BDESVC. O QUE PARA: Gerenciamento/desbloqueio automatico do BitLocker para de funcionar (nao marque se usa discos criptografados com BitLocker).",
                IsRecommended = false,
                IsSelected = false,
                IsApplied = () => IsServiceDisabled("BDESVC"),
                Revert = (log) => EnableServices(new[] { "BDESVC" }, 3, log),
                Execute = (log, snap) => DisableServices(new[] { "BDESVC" }, log)
            });

            list.Add(new OptimizationItem
            {
                Id = "svc_office_c2r",
                Category = TweakCategory.ProcessesAndRam,
                Title = "Desativar Microsoft Office Click-to-Run Service (ClickToRunSvc)",
                Description = "O QUE FAZ: Para e desativa ClickToRunSvc. O QUE PARA: Atualizacoes e execucao do Microsoft Office Click-to-Run param ate reativar o servico.",
                IsRecommended = false,
                IsSelected = false,
                IsApplied = () => IsServiceDisabled("ClickToRunSvc"),
                Revert = (log) => EnableServices(new[] { "ClickToRunSvc" }, 2, log),
                Execute = (log, snap) => DisableServices(new[] { "ClickToRunSvc" }, log)
            });

            list.Add(new OptimizationItem
            {
                Id = "svc_eventlog",
                Category = TweakCategory.ProcessesAndRam,
                Title = "Desativar Log de Eventos do Windows (EventLog)",
                Description = "O QUE FAZ: Para e desativa o servico EventLog. O QUE PARA: O Visualizador de Eventos e logs de auditoria/diagnostico param completamente de registrar eventos.",
                IsRecommended = false,
                IsExtreme = true,
                IsSelected = false,
                IsApplied = () => IsServiceDisabled("EventLog"),
                Revert = (log) => EnableServices(new[] { "EventLog" }, 2, log),
                Execute = (log, snap) => DisableServices(new[] { "EventLog" }, log)
            });

            // ==================== 2. PRIVACIDADE & SISTEMA ====================
            list.Add(new OptimizationItem
            {
                Id = "tasks_telemetry",
                Category = TweakCategory.PrivacyAndSystem,
                Title = "Desativar tarefas agendadas de telemetria e diagnostico",
                Description = "Desativa tarefas do CEIP, Application Experience, DiskDiagnostic, Feedback/Siuf, Autochk\\Proxy e Power Efficiency.",
                IsRecommended = true,
                IsSelected = true,
                IsApplied = () => GetDword(Registry.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\DataCollection", "AllowTelemetry", 1) == 0,
                Execute = (log, snap) =>
                {
                    SetDword(Registry.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\DataCollection", "AllowTelemetry", 0, log);
                    RunPowerShell(@"
$paths = @(
    '\Microsoft\Windows\Application Experience*',
    '\Microsoft\Windows\Customer Experience Improvement Program*',
    '\Microsoft\Windows\Diagnosis*',
    '\Microsoft\Windows\DiskDiagnostic*',
    '\Microsoft\Windows\Maps*',
    '\Microsoft\Windows\PI*',
    '\Microsoft\Windows\Power Efficiency Diagnostics*'
)
Get-ScheduledTask | Where-Object {
    $p = $_.TaskPath
    ($paths | Where-Object { $p -like $_ }).Count -gt 0
} | Disable-ScheduledTask -ErrorAction SilentlyContinue | Out-Null
Disable-ScheduledTask -TaskName '\Microsoft\Windows\Autochk\Proxy' -ErrorAction SilentlyContinue | Out-Null
Disable-ScheduledTask -TaskName '\Microsoft\Windows\Feedback\Siuf\DmClient' -ErrorAction SilentlyContinue | Out-Null
Disable-ScheduledTask -TaskName '\Microsoft\Windows\Feedback\Siuf\DmClientOnScenarioDownload' -ErrorAction SilentlyContinue | Out-Null
", log, "Tarefas Agendadas");
                    log("OK", "Tarefas agendadas de telemetria desativadas.");
                }
            });

            list.Add(new OptimizationItem
            {
                Id = "ui_widgets_copilot_ai",
                Category = TweakCategory.PrivacyAndSystem,
                Title = "Desativar Widgets, Copilot, Bing no Iniciar e Sugestoes",
                Description = "O QUE FAZ: Remove pacote WebExperience (Widgets), bloqueia Copilot, busca Bing no Iniciar e anuncios. O QUE PARA: Painel de Widgets na barra de tarefas, Copilot e sugestoes online no Menu Iniciar.",
                IsRecommended = true,
                IsSelected = true,
                IsApplied = () => GetDword(Registry.CurrentUser, @"Software\Policies\Microsoft\Windows\WindowsCopilot", "TurnOffWindowsCopilot", 0) == 1 && GetDword(Registry.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Search", "BingSearchEnabled", 1) == 0,
                Revert = (log) =>
                {
                    SetDword(Registry.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", "TaskbarDa", 1, log, true);
                    DeleteRegValue(Registry.LocalMachine, @"SOFTWARE\Policies\Microsoft\Dsh", "AllowNewsAndInterests");
                    DeleteRegValue(Registry.CurrentUser, @"Software\Policies\Microsoft\Windows\WindowsCopilot", "TurnOffWindowsCopilot");
                    DeleteRegValue(Registry.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\WindowsCopilot", "TurnOffWindowsCopilot");
                    SetDword(Registry.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Search", "BingSearchEnabled", 1, log);
                    DeleteRegValue(Registry.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\Windows Search", "DisableWebSearch");
                    log("OK", "Copilot e Bing no Iniciar restaurados.");
                },
                Execute = (log, snap) =>
                {
                    SetDword(Registry.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", "TaskbarDa", 0, log, true);
                    SetDword(Registry.LocalMachine, @"SOFTWARE\Policies\Microsoft\Dsh", "AllowNewsAndInterests", 0, log, true);
                    SetDword(Registry.CurrentUser, @"Software\Policies\Microsoft\Windows\WindowsCopilot", "TurnOffWindowsCopilot", 1, log);
                    SetDword(Registry.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\WindowsCopilot", "TurnOffWindowsCopilot", 1, log);
                    SetDword(Registry.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Search", "BingSearchEnabled", 0, log);
                    SetDword(Registry.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Search", "CortanaConsent", 0, log);
                    SetDword(Registry.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\Windows Search", "DisableWebSearch", 1, log);
                    SetDword(Registry.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", "Start_IrisRecommendations", 0, log);
                    KillProcesses(new[] { "Widgets", "WidgetService" });
                    RunPowerShell("Get-AppxPackage -AllUsers '*WebExperience*' -ErrorAction SilentlyContinue | Remove-AppxPackage -AllUsers -ErrorAction SilentlyContinue", log, "Widgets WebExperience", 30000);
                    log("OK", "Widgets (WebExperience), Copilot e Bing no Iniciar desativados.");
                }
            });

            list.Add(new OptimizationItem
            {
                Id = "browsers_bg",
                Category = TweakCategory.PrivacyAndSystem,
                Title = "Bloquear Edge/Chrome em segundo plano + Economia de Memoria Chrome",
                Description = "O QUE FAZ: Impede Edge/Chrome de rodar em segundo plano ao fechar e forca HighEfficiencyModeState=1 (Economia de Memoria no Chrome). O QUE PARA: Apps/extensoes em segundo plano param ao fechar o navegador.",
                IsRecommended = true,
                IsSelected = true,
                IsApplied = () => GetDword(Registry.LocalMachine, @"SOFTWARE\Policies\Google\Chrome", "BackgroundModeEnabled", 1) == 0 && GetDword(Registry.LocalMachine, @"SOFTWARE\Policies\Google\Chrome", "HighEfficiencyModeState", 0) == 1,
                Revert = (log) =>
                {
                    DeleteRegValue(Registry.LocalMachine, @"SOFTWARE\Policies\Microsoft\Edge", "StartupBoostEnabled");
                    DeleteRegValue(Registry.LocalMachine, @"SOFTWARE\Policies\Microsoft\Edge", "BackgroundModeEnabled");
                    DeleteRegValue(Registry.LocalMachine, @"SOFTWARE\Policies\Google\Chrome", "BackgroundModeEnabled");
                    DeleteRegValue(Registry.LocalMachine, @"SOFTWARE\Policies\Google\Chrome", "HighEfficiencyModeState");
                    log("OK", "Politicas de segundo plano do Edge e Chrome removidas.");
                },
                Execute = (log, snap) =>
                {
                    SetDword(Registry.LocalMachine, @"SOFTWARE\Policies\Microsoft\Edge", "StartupBoostEnabled", 0, log);
                    SetDword(Registry.LocalMachine, @"SOFTWARE\Policies\Microsoft\Edge", "BackgroundModeEnabled", 0, log);
                    SetDword(Registry.LocalMachine, @"SOFTWARE\Policies\Google\Chrome", "BackgroundModeEnabled", 0, log);
                    SetDword(Registry.LocalMachine, @"SOFTWARE\Policies\Google\Chrome", "HighEfficiencyModeState", 1, log);
                    KillProcesses(new[] { "msedge", "msedgewebview2" });
                    log("OK", "Segundo plano Edge/Chrome bloqueado e Economia de Memoria do Chrome ativada (verifique em chrome://policy).");
                }
            });

            list.Add(new OptimizationItem
            {
                Id = "uwp_background",
                Category = TweakCategory.PrivacyAndSystem,
                Title = "Desativar Apps em Segundo Plano e CrossDeviceResume",
                Description = "Impede aplicativos UWP ociosos e continuidade de celular de rodarem em segundo plano.",
                IsRecommended = true,
                IsSelected = true,
                IsApplied = () => GetDword(Registry.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\BackgroundAccessApplications", "GlobalUserDisabled", 0) == 1,
                Revert = (log) =>
                {
                    SetDword(Registry.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\BackgroundAccessApplications", "GlobalUserDisabled", 0, log);
                    SetDword(Registry.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\CrossDeviceResume\Configuration", "IsResumeAllowed", 1, log);
                    log("OK", "Apps em segundo plano e CrossDeviceResume reativados.");
                },
                Execute = (log, snap) =>
                {
                    SetDword(Registry.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\BackgroundAccessApplications", "GlobalUserDisabled", 1, log);
                    SetDword(Registry.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\CrossDeviceResume\Configuration", "IsResumeAllowed", 0, log);
                    KillProcesses(new[] { "CrossDeviceResume" });
                    log("OK", "Apps em segundo plano e CrossDeviceResume desativados.");
                }
            });

            list.Add(new OptimizationItem
            {
                Id = "qol_tweaks",
                Category = TweakCategory.PrivacyAndSystem,
                Title = "Qualidade de Vida: Mouse sem aceleracao, Extensoes, LongPaths, NumLock",
                Description = "Desativa aceleracao do mouse (jogos), mostra extensoes de arquivo, ativa caminhos >260 chars (dev), NumLock no boot e oculta icone 'Saiba mais' do Spotlight.",
                IsRecommended = true,
                IsSelected = true,
                IsApplied = () => GetDword(Registry.LocalMachine, @"SYSTEM\CurrentControlSet\Control\FileSystem", "LongPathsEnabled", 0) == 1 && GetDword(Registry.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", "HideFileExt", 1) == 0,
                Execute = (log, snap) =>
                {
                    // Mouse acceleration off
                    SetString(Registry.CurrentUser, @"Control Panel\Mouse", "MouseSpeed", "0", log);
                    SetString(Registry.CurrentUser, @"Control Panel\Mouse", "MouseThreshold1", "0", log);
                    SetString(Registry.CurrentUser, @"Control Panel\Mouse", "MouseThreshold2", "0", log);
                    // File extensions & Long Paths & NumLock
                    SetDword(Registry.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced", "HideFileExt", 0, log);
                    SetDword(Registry.LocalMachine, @"SYSTEM\CurrentControlSet\Control\FileSystem", "LongPathsEnabled", 1, log);
                    SetString(Registry.CurrentUser, @"Control Panel\Keyboard", "InitialKeyboardIndicators", "2", log);
                    // Hide Windows Spotlight desktop icon
                    SetDword(Registry.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Explorer\HideDesktopIcons\NewStartPanel", "{2cc5ca98-6485-489a-920e-b3e88a6ccce3}", 1, log);
                    log("OK", "Ajustes de mouse, Explorer, LongPaths, NumLock e Spotlight aplicados.");
                }
            });

            list.Add(new OptimizationItem
            {
                Id = "classic_context_menu",
                Category = TweakCategory.PrivacyAndSystem,
                Title = "Restaurar Menu de Contexto Classico (Botao Direito)",
                Description = "Mostra todas as opcoes no clique direito sem precisar clicar em 'Mostrar mais opcoes'.",
                IsRecommended = false,
                IsSelected = false,
                Execute = (log, snap) =>
                {
                    try
                    {
                        using (var key = Registry.CurrentUser.CreateSubKey(@"Software\Classes\CLSID\{86ca1aa0-34aa-4e8b-a509-50c905bae2a2}\InprocServer32"))
                        {
                            key.SetValue("", "", RegistryValueKind.String);
                        }
                        log("OK", "Menu de contexto classico ativado (efeito apos reiniciar Explorer/PC).");
                    }
                    catch (Exception ex) { log("AVISO", ex.Message); }
                }
            });

            list.Add(new OptimizationItem
            {
                Id = "optional_features",
                Category = TweakCategory.OneTimeActions,
                Title = "Desativar recursos opcionais legados (XPS, WorkFolders, PowerShell v2)",
                Description = "Remove componentes legados mantendo WSL2, Hyper-V e Maquina Virtual intactos.",
                IsRecommended = true,
                IsSelected = true,
                Execute = (log, snap) =>
                {
                    RunPowerShell(@"
foreach ($f in @('WorkFolders-Client', 'Printing-XPSServices-Features', 'MicrosoftWindowsPowerShellV2Root')) {
    $feat = Get-WindowsOptionalFeature -Online -FeatureName $f -ErrorAction SilentlyContinue
    if ($feat -and $feat.State -eq 'Enabled') {
        Disable-WindowsOptionalFeature -Online -FeatureName $f -NoRestart -ErrorAction SilentlyContinue | Out-Null
    }
}
", log, "Recursos Opcionais", 60000);
                    log("OK", "Recursos opcionais legados verificados/desativados.");
                }
            });

            // ==================== 3. BLOATWARE & APPS ====================
            list.Add(new OptimizationItem
            {
                Id = "appx_bloat",
                Category = TweakCategory.OneTimeActions,
                Title = "Remover Bloatware nativo da Microsoft Store (AppX)",
                Description = "Remove Clipchamp, Bing News/Weather/Search, Solitaire, OfficeHub, Teams, Outlook New, GetHelp, StickyNotes, ToDo, DevHome, PowerAutomate, Copilot, Cortana, FeedbackHub. (Mantem Store, Winget, Terminal, Calc, Fotos, Xbox).",
                IsRecommended = true,
                IsSelected = true,
                Execute = (log, snap) =>
                {
                    RunPowerShell(@"
$bloat = @(
    'Clipchamp.Clipchamp',
    'Microsoft.BingNews',
    'Microsoft.BingWeather',
    'Microsoft.BingSearch',
    'Microsoft.MicrosoftSolitaireCollection',
    'Microsoft.MicrosoftOfficeHub',
    'MSTeams',
    'MicrosoftTeams',
    'Microsoft.OutlookForWindows',
    'Microsoft.GetHelp',
    'Microsoft.Getstarted',
    'Microsoft.MicrosoftStickyNotes',
    'Microsoft.Todos',
    'Microsoft.ZuneVideo',
    'MicrosoftCorporationII.QuickAssist',
    'Microsoft.Windows.DevHome',
    'Microsoft.PowerAutomateDesktop',
    'Microsoft.Copilot',
    'Microsoft.549981C3F5F10',
    'Microsoft.WindowsFeedbackHub',
    'Microsoft.StartExperiencesApp'
)
foreach ($app in $bloat) {
    Get-AppxPackage -AllUsers -Name ""*$app*"" -ErrorAction SilentlyContinue | Remove-AppxPackage -AllUsers -ErrorAction SilentlyContinue
    Get-AppxProvisionedPackage -Online -ErrorAction SilentlyContinue | Where-Object { $_.DisplayName -like ""*$app*"" } | Remove-AppxProvisionedPackage -Online -ErrorAction SilentlyContinue | Out-Null
}
", log, "Remocao AppX");
                    log("OK", "Pacotes bloatware da Microsoft Store removidos.");
                }
            });

            list.Add(new OptimizationItem
            {
                Id = "remove_onedrive",
                Category = TweakCategory.BloatwareAndApps,
                Title = "Desativar / Remover Microsoft OneDrive",
                Description = "Encerra o OneDrive, desativa na inicializacao e executa o desinstalador oficial (nao apaga arquivos ja salvos localmente).",
                IsRecommended = false,
                IsSelected = false,
                Execute = (log, snap) =>
                {
                    KillProcesses(new[] { "OneDrive" });
                    SetDword(Registry.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\OneDrive", "DisableFileSyncNGSC", 1, log);
                    RunPowerShell(@"
$setup = ""$env:SystemRoot\System32\OneDriveSetup.exe""
if (-not (Test-Path $setup)) { $setup = ""$env:SystemRoot\SysWOW64\OneDriveSetup.exe"" }
if (Test-Path $setup) { Start-Process $setup -ArgumentList '/uninstall' -Wait -NoNewWindow -ErrorAction SilentlyContinue }
", log, "OneDrive");
                    log("OK", "OneDrive desativado/removido.");
                }
            });

            // ==================== 4. ENERGIA & GPU ====================
            list.Add(new OptimizationItem
            {
                Id = "power_no_sleep",
                Category = TweakCategory.PowerAndGpu,
                Title = "Desativar Hibernacao, Suspensao, Desligamento de Monitor e PCIe ASPM",
                Description = "Executa powercfg -h off (libera GBs no SSD), zera suspensao, disco, monitor e gerenciamento de enlace PCIe.",
                IsRecommended = true,
                IsSelected = true,
                IsApplied = () => GetDword(Registry.LocalMachine, @"SYSTEM\CurrentControlSet\Control\Power", "HibernateEnabled", 1) == 0,
                Execute = (log, snap) =>
                {
                    RunCmd("powercfg", "-h off", log);
                    RunCmd("powercfg", "/change standby-timeout-ac 0", log);
                    RunCmd("powercfg", "/change standby-timeout-dc 0", log);
                    RunCmd("powercfg", "/change hibernate-timeout-ac 0", log);
                    RunCmd("powercfg", "/change hibernate-timeout-dc 0", log);
                    RunCmd("powercfg", "/change disk-timeout-ac 0", log);
                    RunCmd("powercfg", "/change disk-timeout-dc 0", log);
                    RunCmd("powercfg", "/change monitor-timeout-ac 0", log);
                    RunCmd("powercfg", "/change monitor-timeout-dc 0", log);
                    RunCmd("powercfg", "/setacvalueindex SCHEME_CURRENT 501a4d13-42af-4429-9fd1-a8218c268e20 ee12f906-d277-404b-b6da-e5fa1a576df5 0", log);
                    RunCmd("powercfg", "/setdcvalueindex SCHEME_CURRENT 501a4d13-42af-4429-9fd1-a8218c268e20 ee12f906-d277-404b-b6da-e5fa1a576df5 0", log);
                    RunCmd("powercfg", "/setactive SCHEME_CURRENT", log);
                    SetString(Registry.CurrentUser, @"Control Panel\Desktop", "ScreenSaveActive", "0", log);
                    log("OK", "Hibernacao, suspensao, desligamento de tela e PCIe Link State desativados.");
                }
            });

            list.Add(new OptimizationItem
            {
                Id = "power_plan_balanced",
                Category = TweakCategory.OneTimeActions,
                Title = "Plano de Energia: Equilibrado (Recomendado para Ryzen X3D e uso geral)",
                Description = "Permite que o driver do chipset estacione nucleos corretamente e maximize o Boost termico.",
                IsRecommended = true,
                IsSelected = true,
                Execute = (log, snap) =>
                {
                    RunCmd("powercfg", "/setactive 381b4222-f694-41f0-9685-ff5bb260df2e", log);
                    log("OK", "Plano de energia Equilibrado ativado.");
                }
            });

            list.Add(new OptimizationItem
            {
                Id = "power_plan_ultimate",
                Category = TweakCategory.OneTimeActions,
                Title = "Plano de Energia: Desempenho Maximo (Ultimate Performance)",
                Description = "Mantem nucleos sempre ativos sem reducao de energia (marque apenas se preferir no lugar do Equilibrado).",
                IsRecommended = false,
                IsSelected = false,
                Execute = (log, snap) =>
                {
                    RunPowerShell(@"
$out = powercfg -duplicatescheme e9a42b02-d5df-448d-aa00-03f14749eb61
if ($out -match '([0-9a-fA-F\-]{36})') {
    powercfg /setactive $matches[1]
}
", log, "Desempenho Maximo");
                    log("OK", "Plano Desempenho Maximo ativado.");
                }
            });

            list.Add(new OptimizationItem
            {
                Id = "gpu_gamemode",
                Category = TweakCategory.PowerAndGpu,
                Title = "Ativar Modo de Jogo do Windows (Game Mode)",
                Description = "O QUE FAZ: Mantem o Modo de Jogo sempre ativo (AllowAutoGameMode / AutoGameModeEnabled = 1). O QUE PARA: Nada; prioriza FPS e estabilidade em jogos.",
                IsRecommended = true,
                IsSelected = true,
                IsApplied = () => GetDword(Registry.CurrentUser, @"Software\Microsoft\GameBar", "AutoGameModeEnabled", 0) == 1,
                Revert = (log) =>
                {
                    SetDword(Registry.CurrentUser, @"Software\Microsoft\GameBar", "AllowAutoGameMode", 0, log);
                    SetDword(Registry.CurrentUser, @"Software\Microsoft\GameBar", "AutoGameModeEnabled", 0, log);
                    log("OK", "Modo de Jogo do Windows desativado.");
                },
                Execute = (log, snap) =>
                {
                    SetDword(Registry.CurrentUser, @"Software\Microsoft\GameBar", "AllowAutoGameMode", 1, log);
                    SetDword(Registry.CurrentUser, @"Software\Microsoft\GameBar", "AutoGameModeEnabled", 1, log);
                    log("OK", "Modo de Jogo do Windows ativado.");
                }
            });

            list.Add(new OptimizationItem
            {
                Id = "gpu_windowed_opt",
                Category = TweakCategory.PowerAndGpu,
                Title = "Otimizacoes para Jogos em Janela (Sistema > Tela > Elementos Graficos)",
                Description = "O QUE FAZ: Ativa SwapEffectUpgradeEnable=1 em DirectX\\UserGpuPreferences. O QUE PARA: Nada; reduz input lag e ativa Auto HDR/VRR em jogos modo janela/sem borda.",
                IsRecommended = true,
                IsSelected = true,
                IsApplied = () =>
                {
                    try
                    {
                        using (var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\DirectX\UserGpuPreferences"))
                        {
                            if (k == null) return false;
                            string v = (k.GetValue("DirectXUserGlobalSettings") ?? "").ToString();
                            return v.IndexOf("SwapEffectUpgradeEnable=1", StringComparison.OrdinalIgnoreCase) >= 0;
                        }
                    }
                    catch { return false; }
                },
                Revert = (log) =>
                {
                    SetString(Registry.CurrentUser, @"Software\Microsoft\DirectX\UserGpuPreferences", "DirectXUserGlobalSettings", "SwapEffectUpgradeEnable=0;", log);
                    log("OK", "Otimizacoes para Jogos em Janela desativadas.");
                },
                Execute = (log, snap) =>
                {
                    SetString(Registry.CurrentUser, @"Software\Microsoft\DirectX\UserGpuPreferences", "DirectXUserGlobalSettings", "SwapEffectUpgradeEnable=1;", log);
                    log("OK", "Otimizacoes para Jogos em Janela ativadas.");
                }
            });

            list.Add(new OptimizationItem
            {
                Id = "gpu_gamemode_hags",
                Category = TweakCategory.PowerAndGpu,
                Title = "Ativar Agendamento de GPU por Hardware (HAGS)",
                Description = "O QUE FAZ: Ativa HwSchMode = 2 para GPUs AMD, NVIDIA e Intel. O QUE PARA: Nada; reduz latencia de renderizacao (efeito apos reiniciar).",
                IsRecommended = true,
                IsSelected = true,
                IsApplied = () => GetDword(Registry.LocalMachine, @"SYSTEM\CurrentControlSet\Control\GraphicsDrivers", "HwSchMode", 1) == 2,
                Revert = (log) =>
                {
                    SetDword(Registry.LocalMachine, @"SYSTEM\CurrentControlSet\Control\GraphicsDrivers", "HwSchMode", 1, log);
                    log("OK", "HAGS restaurado para padrao.");
                },
                Execute = (log, snap) =>
                {
                    SetDword(Registry.LocalMachine, @"SYSTEM\CurrentControlSet\Control\GraphicsDrivers", "HwSchMode", 2, log);
                    log("OK", "HAGS ativado (reinicie o PC).");
                }
            });

            list.Add(new OptimizationItem
            {
                Id = "gpu_vendor_telemetry",
                Category = TweakCategory.PowerAndGpu,
                Title = "Limpar telemetria de driver de GPU (Auto-detecta AMD / NVIDIA)",
                Description = "Se NVIDIA: desativa servico/tarefas NvTelemetry. Se AMD: desativa telemetria/anuncios do Adrenalin sem afetar o driver.",
                IsRecommended = true,
                IsSelected = true,
                IsApplied = () => GetDword(Registry.LocalMachine, @"SOFTWARE\AMD\CN", "EnableUserExperience", 1) == 0 || IsServiceDisabled("NvTelemetryContainer"),
                Execute = (log, snap) =>
                {
                    // Universal: check NVIDIA telemetry service & tasks if present
                    DisableServices(new[] { "NvTelemetryContainer" }, log);
                    RunPowerShell(@"
Get-ScheduledTask | Where-Object { $_.TaskName -like 'NvTmRep*' -or $_.TaskName -like 'NvTmMon*' } | Disable-ScheduledTask -ErrorAction SilentlyContinue | Out-Null
", log, "GPU Telemetry");

                    // AMD Adrenalin telemetry/overlay registry keys if present
                    SetDword(Registry.LocalMachine, @"SOFTWARE\AMD\CN", "EnableUserExperience", 0, log);
                    SetDword(Registry.CurrentUser, @"Software\AMD\CN", "EnableUserExperience", 0, log);
                    log("OK", string.Format("Limpeza de telemetria aplicada para GPU detectada ({0}).", snap.GpuVendor));
                }
            });

            list.Add(new OptimizationItem
            {
                Id = "disable_hvci",
                Category = TweakCategory.PowerAndGpu,
                Title = "Desativar Isolamento de Nucleo / Integridade da Memoria (HVCI/VBS)",
                Description = "O QUE FAZ: Desativa HVCI/VBS no registro. O QUE PARA: Isolamento de nucleo por virtualizacao para de rodar (libera ~250-400 MB e melhora FPS), reduzindo uma camada extra de protecao contra drivers maliciosos.",
                IsRecommended = false,
                IsSelected = false,
                IsApplied = () => GetDword(Registry.LocalMachine, @"SYSTEM\CurrentControlSet\Control\DeviceGuard\Scenarios\HypervisorEnforcedCodeIntegrity", "Enabled", 1) == 0,
                Revert = (log) =>
                {
                    SetDword(Registry.LocalMachine, @"SYSTEM\CurrentControlSet\Control\DeviceGuard\Scenarios\HypervisorEnforcedCodeIntegrity", "Enabled", 1, log);
                    SetDword(Registry.LocalMachine, @"SYSTEM\CurrentControlSet\Control\DeviceGuard", "EnableVirtualizationBasedSecurity", 1, log);
                    log("OK", "HVCI/VBS reativado. Reinicie o PC.");
                },
                Execute = (log, snap) =>
                {
                    SetDword(Registry.LocalMachine, @"SYSTEM\CurrentControlSet\Control\DeviceGuard\Scenarios\HypervisorEnforcedCodeIntegrity", "Enabled", 0, log);
                    SetDword(Registry.LocalMachine, @"SYSTEM\CurrentControlSet\Control\DeviceGuard", "EnableVirtualizationBasedSecurity", 0, log);
                    log("OK", "HVCI/VBS configurado para desativar no proximo reinicio.");
                }
            });

            // ==================== 5. WINDOWS DEFENDER ====================
            list.Add(new OptimizationItem
            {
                Id = "disable_defender",
                Category = TweakCategory.WindowsDefender,
                Title = "Desativar Windows Defender completamente (Politicas + Registro)",
                Description = "O QUE FAZ: Desliga protecao em tempo real, nuvem e oculta icone da bandeja. O QUE PARA: Todo o antivirus nativo do Windows para de proteger contra virus/ransomware em tempo real. Exige desligar 'Protecao contra Violacao' antes.",
                IsRecommended = false,
                IsExtreme = true,
                IsSelected = false,
                IsApplied = () => GetDword(Registry.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows Defender", "DisableAntiSpyware", 0) == 1,
                Revert = (log) => EnableWindowsDefender(log),
                Execute = (log, snap) => DisableWindowsDefender(log, snap)
            });

            // ==================== EXTRA: RAM PROFUNDA & PROCESSOS ====================
            list.Add(new OptimizationItem
            {
                Id = "mem_compression_off",
                Category = TweakCategory.ProcessesAndRam,
                Title = "Desativar Compressao de Memoria e Page Combining (MMAgent)",
                Description = "O QUE FAZ: Desativa a compressao de memoria RAM (MMAgent). O QUE PARA: O Windows para de comprimir paginas na RAM; em PCs com 8GB pode encher a RAM mais rapido, mas em 16GB/32GB+ reduz uso de CPU.",
                IsRecommended = false,
                IsExtreme = true,
                IsSelected = false,
                Execute = (log, snap) =>
                {
                    RunPowerShell("Disable-MMAgent -MemoryCompression -PageCombining -ErrorAction SilentlyContinue", log, "MMAgent");
                    log("OK", "Compressao de memoria e Page Combining desativados.");
                }
            });

            list.Add(new OptimizationItem
            {
                Id = "mem_kernel_tuning",
                Category = TweakCategory.ProcessesAndRam,
                Title = "Otimizar Gerenciamento de Memoria do Kernel (DisablePagingExecutive)",
                Description = "O QUE FAZ: Mantem drivers e nucleo do sistema na RAM fisica (DisablePagingExecutive = 1). O QUE PARA: Nada para de funcionar; apenas exige mais RAM livre para o kernel (ideal para 16GB/32GB+).",
                IsRecommended = true,
                IsSelected = true,
                IsApplied = () => GetDword(Registry.LocalMachine, @"SYSTEM\CurrentControlSet\Control\Session Manager\Memory Management", "DisablePagingExecutive", 0) == 1,
                Revert = (log) =>
                {
                    SetDword(Registry.LocalMachine, @"SYSTEM\CurrentControlSet\Control\Session Manager\Memory Management", "DisablePagingExecutive", 0, log);
                    log("OK", "DisablePagingExecutive restaurado para 0.");
                },
                Execute = (log, snap) =>
                {
                    SetDword(Registry.LocalMachine, @"SYSTEM\CurrentControlSet\Control\Session Manager\Memory Management", "DisablePagingExecutive", 1, log);
                    SetDword(Registry.LocalMachine, @"SYSTEM\CurrentControlSet\Control\Session Manager\Memory Management", "LargeSystemCache", 0, log);
                    log("OK", "Kernel Memory Management otimizado.");
                }
            });

            list.Add(new OptimizationItem
            {
                Id = "svc_deep_user",
                Category = TweakCategory.ProcessesAndRam,
                Title = "Desativar servicos profundos de sincronizacao e diagnostico extra",
                Description = "O QUE FAZ: Desativa OneSyncSvc, UserDataSvc, UnistoreSvc, PimIndex, Messaging, diagnosticshub, TroubleshootingSvc, PrintNotify. O QUE PARA: Sincronizacao de Contatos/Email/Calendario nativos do Windows e solucionador de problemas automatico.",
                IsRecommended = false,
                IsExtreme = true,
                IsSelected = false,
                IsApplied = () => IsServiceDisabled("TroubleshootingSvc") && IsServiceDisabled("PrintNotify"),
                Revert = (log) =>
                {
                    EnableServices(new[] { "OneSyncSvc", "UserDataSvc", "UnistoreSvc", "PimIndexMaintenanceSvc", "MessagingService", "ConsentUxUserSvc", "diagnosticshub.standardcollector.service", "TroubleshootingSvc", "wercplsupport", "PrintNotify" }, 3, log);
                    DeleteRegValue(Registry.LocalMachine, @"SOFTWARE\Microsoft\Windows\Windows Error Reporting", "Disabled");
                },
                Execute = (log, snap) =>
                {
                    DisableServices(new[]
                    {
                        "OneSyncSvc", "UserDataSvc", "UnistoreSvc", "PimIndexMaintenanceSvc",
                        "MessagingService", "ConsentUxUserSvc", "diagnosticshub.standardcollector.service",
                        "TroubleshootingSvc", "wercplsupport", "PrintNotify"
                    }, log);
                    SetDword(Registry.LocalMachine, @"SOFTWARE\Microsoft\Windows\Windows Error Reporting", "Disabled", 1, log);
                }
            });

            list.Add(new OptimizationItem
            {
                Id = "svc_network_discovery",
                Category = TweakCategory.ProcessesAndRam,
                Title = "Desativar Descoberta de Rede, UPnP, SSDP e NetBIOS (lmhosts)",
                Description = "O QUE FAZ: Desativa lmhosts, SSDPSRV, upnphost, fdPHost, FDResPub, lltdsvc, NcbService. O QUE PARA: Descoberta automatica de outros PCs, pastas compartilhadas, impressoras na rede e transmissao DLNA/Cast na rede local.",
                IsRecommended = false,
                IsExtreme = true,
                IsSelected = false,
                IsApplied = () => IsServiceDisabled("SSDPSRV") && IsServiceDisabled("upnphost") && IsServiceDisabled("FDResPub"),
                Revert = (log) => EnableServices(new[] { "lmhosts", "SSDPSRV", "upnphost", "fdPHost", "FDResPub", "lltdsvc", "NcbService" }, 3, log),
                Execute = (log, snap) =>
                {
                    DisableServices(new[] { "lmhosts", "SSDPSRV", "upnphost", "fdPHost", "FDResPub", "lltdsvc", "NcbService" }, log);
                }
            });

            // ==================== EXTRA: PRIVACIDADE, VISUAL & LIMPEZA ====================
            list.Add(new OptimizationItem
            {
                Id = "gamedvr_off",
                Category = TweakCategory.PrivacyAndSystem,
                Title = "Desativar GameDVR e gravacao em segundo plano (GameBarPresenceWriter)",
                Description = "Impede gravacao oculta de tela pelo Windows e elimina processos GameBarPresenceWriter.exe.",
                IsRecommended = true,
                IsSelected = true,
                IsApplied = () => GetDword(Registry.CurrentUser, @"System\GameConfigStore", "GameDVR_Enabled", 1) == 0,
                Revert = (log) =>
                {
                    SetDword(Registry.CurrentUser, @"System\GameConfigStore", "GameDVR_Enabled", 1, log);
                    SetDword(Registry.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\GameDVR", "AppCaptureEnabled", 1, log);
                    DeleteRegValue(Registry.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\GameDVR", "AllowGameDVR");
                    log("OK", "GameDVR restaurado.");
                },
                Execute = (log, snap) =>
                {
                    SetDword(Registry.CurrentUser, @"System\GameConfigStore", "GameDVR_Enabled", 0, log);
                    SetDword(Registry.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\GameDVR", "AppCaptureEnabled", 0, log);
                    SetDword(Registry.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\GameDVR", "AllowGameDVR", 0, log);
                    KillProcesses(new[] { "GameBarPresenceWriter" });
                    log("OK", "GameDVR e gravacao em segundo plano desativados.");
                }
            });

            list.Add(new OptimizationItem
            {
                Id = "delivery_opt_off",
                Category = TweakCategory.PrivacyAndSystem,
                Title = "Desativar Otimizacao de Entrega P2P do Windows Update (DoSvc)",
                Description = "Impede o Windows de usar sua banda e RAM para enviar atualizacoes a outros PCs na internet.",
                IsRecommended = true,
                IsSelected = true,
                IsApplied = () => GetDword(Registry.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\DeliveryOptimization", "DODownloadMode", 1) == 0,
                Revert = (log) =>
                {
                    DeleteRegValue(Registry.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\DeliveryOptimization", "DODownloadMode");
                    EnableServices(new[] { "DoSvc" }, 2, log);
                },
                Execute = (log, snap) =>
                {
                    SetDword(Registry.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\DeliveryOptimization", "DODownloadMode", 0, log);
                    DisableServices(new[] { "DoSvc" }, log);
                }
            });

            list.Add(new OptimizationItem
            {
                Id = "visual_transparency_off",
                Category = TweakCategory.PrivacyAndSystem,
                Title = "Desativar Transparencia e efeitos visuais pesados (Menos RAM no dwm.exe)",
                Description = "O QUE FAZ: Desativa transparencia do Windows 11. O QUE PARA: Efeitos de vidro/desfoque (Acrylic/Mica) nas janelas e barra de tarefas somem, deixando o visual solido e economizando RAM/VRAM no dwm.exe.",
                IsRecommended = false,
                IsExtreme = true,
                IsSelected = false,
                IsApplied = () => GetDword(Registry.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "EnableTransparency", 1) == 0,
                Revert = (log) =>
                {
                    SetDword(Registry.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "EnableTransparency", 1, log);
                    log("OK", "Transparencia do Windows reativada.");
                },
                Execute = (log, snap) =>
                {
                    SetDword(Registry.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "EnableTransparency", 0, log);
                    log("OK", "Transparencia do Windows desativada.");
                }
            });

            list.Add(new OptimizationItem
            {
                Id = "temp_cleanup",
                Category = TweakCategory.OneTimeActions,
                Title = "Limpeza Profunda: %TEMP%, Windows\\Temp, Prefetch, ThumbCache e Update",
                Description = "O QUE FAZ: Limpa %TEMP%, C:\\Windows\\Temp, Prefetch, cache de miniaturas, CrashDumps e downloads antigos do Update. O QUE PARA: Nada; apenas arquivos temporarios/lixo.",
                IsRecommended = true,
                IsSelected = true,
                Execute = (log, snap) =>
                {
                    RunPowerShell(@"
$dirs = @(
    $env:TEMP,
    ""$env:SystemRoot\Temp"",
    ""$env:SystemRoot\Prefetch"",
    ""$env:SystemRoot\SoftwareDistribution\Download"",
    ""$env:LOCALAPPDATA\CrashDumps""
)
foreach ($d in $dirs) {
    if (Test-Path $d) {
        Get-ChildItem -Path $d -Force -ErrorAction SilentlyContinue | Remove-Item -Recurse -Force -ErrorAction SilentlyContinue
    }
}
$thumb = ""$env:LOCALAPPDATA\Microsoft\Windows\Explorer""
if (Test-Path $thumb) {
    Get-ChildItem -Path $thumb -Filter 'thumbcache_*.db' -Force -ErrorAction SilentlyContinue | Remove-Item -Force -ErrorAction SilentlyContinue
}
", log, "Limpeza Temp");
                    log("OK", "Arquivos temporarios, Prefetch, ThumbCache e cache do Update limpos.");
                }
            });

            // ==================== 6. REDE & LATENCIA ====================
            list.Add(new OptimizationItem
            {
                Id = "net_nagle_throttling",
                Category = TweakCategory.NetworkAndLatency,
                Title = "Reduzir Latencia de Rede em Jogos (Nagle's Algorithm + NetworkThrottling)",
                Description = "Define NetworkThrottlingIndex = FFFFFFFF e TcpAckFrequency/TCPNoDelay = 1 nas interfaces de rede ativas.",
                IsRecommended = true,
                IsSelected = true,
                Execute = (log, snap) =>
                {
                    SetDword(Registry.LocalMachine, @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\Multimedia\SystemProfile", "NetworkThrottlingIndex", unchecked((int)0xFFFFFFFF), log);
                    SetDword(Registry.LocalMachine, @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\Multimedia\SystemProfile", "SystemResponsiveness", 0, log);
                    RunPowerShell(@"
Get-ChildItem 'HKLM:\SYSTEM\CurrentControlSet\Services\Tcpip\Parameters\Interfaces' | ForEach-Object {
    Set-ItemProperty -Path $_.PSPath -Name 'TcpAckFrequency' -Value 1 -Type DWord -ErrorAction SilentlyContinue
    Set-ItemProperty -Path $_.PSPath -Name 'TCPNoDelay' -Value 1 -Type DWord -ErrorAction SilentlyContinue
}
", log, "Nagle");
                    log("OK", "Otimizacoes de latencia de rede aplicadas.");
                }
            });

            list.Add(new OptimizationItem
            {
                Id = "net_dns_flush",
                Category = TweakCategory.OneTimeActions,
                Title = "Limpar Cache DNS e renovar sockets de rede (ipconfig /flushdns)",
                Description = "O QUE FAZ: Limpa o cache DNS local. O QUE PARA: Nada; apenas renova a resolucao de enderecos.",
                IsRecommended = true,
                IsSelected = true,
                Execute = (log, snap) =>
                {
                    RunCmd("ipconfig", "/flushdns", log);
                    log("OK", "Cache DNS limpo.");
                }
            });

            // ==================== EXTRA: JOGOS, SSD & ANTI-BLOAT FUTURO ====================
            list.Add(new OptimizationItem
            {
                Id = "mmcss_games",
                Category = TweakCategory.PowerAndGpu,
                Title = "Prioridade MMCSS para Jogos + Win32PrioritySeparation (0x26)",
                Description = "O QUE FAZ: Prioriza GPU/CPU para jogos em primeiro plano (MMCSS Tasks\\Games + Win32PrioritySeparation = 0x26). O QUE PARA: Nada; melhora frame pacing e resposta.",
                IsRecommended = true,
                IsSelected = true,
                IsApplied = () => GetDword(Registry.LocalMachine, @"SYSTEM\CurrentControlSet\Control\PriorityControl", "Win32PrioritySeparation", 2) == 0x26,
                Revert = (log) =>
                {
                    SetDword(Registry.LocalMachine, @"SYSTEM\CurrentControlSet\Control\PriorityControl", "Win32PrioritySeparation", 2, log);
                    log("OK", "Win32PrioritySeparation restaurado para padrao (2).");
                },
                Execute = (log, snap) =>
                {
                    string gamesKey = @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\Multimedia\SystemProfile\Tasks\Games";
                    SetDword(Registry.LocalMachine, gamesKey, "GPU Priority", 8, log);
                    SetDword(Registry.LocalMachine, gamesKey, "Priority", 6, log);
                    SetString(Registry.LocalMachine, gamesKey, "Scheduling Category", "High", log);
                    SetString(Registry.LocalMachine, gamesKey, "SFIO Priority", "High", log);
                    SetDword(Registry.LocalMachine, @"SYSTEM\CurrentControlSet\Control\PriorityControl", "Win32PrioritySeparation", 0x26, log);
                    log("OK", "Prioridade MMCSS de jogos e Win32PrioritySeparation aplicados.");
                }
            });

            list.Add(new OptimizationItem
            {
                Id = "ssd_lastaccess",
                Category = TweakCategory.PowerAndGpu,
                Title = "Otimizar SSD/NVMe (Desativar LastAccess Timestamp)",
                Description = "O QUE FAZ: Impede o Windows de gravar data de ultimo acesso a cada arquivo lido (fsutil). O QUE PARA: Apenas a data 'Ultimo Acesso' nao e atualizada; reduz escritas no SSD.",
                IsRecommended = true,
                IsSelected = true,
                IsApplied = () => GetDword(Registry.LocalMachine, @"SYSTEM\CurrentControlSet\Control\FileSystem", "NtfsDisableLastAccessUpdate", 0) != 0,
                Execute = (log, snap) =>
                {
                    RunCmd("fsutil", "behavior set disablelastaccess 1", log);
                    log("OK", "LastAccess Timestamp desativado para preservar e acelerar o SSD.");
                }
            });

            list.Add(new OptimizationItem
            {
                Id = "block_consumer_features",
                Category = TweakCategory.BloatwareAndApps,
                Title = "Bloquear instalacao automatica de apps patrocinados (ConsumerFeatures)",
                Description = "O QUE FAZ: Impede o Windows Update de instalar Candy Crush, TikTok, etc. sozinho. O QUE PARA: Apenas sugestoes/instalacoes automaticas de apps patrocinados.",
                IsRecommended = true,
                IsSelected = true,
                IsApplied = () => GetDword(Registry.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\CloudContent", "DisableWindowsConsumerFeatures", 0) == 1,
                Revert = (log) =>
                {
                    DeleteRegValue(Registry.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\CloudContent", "DisableWindowsConsumerFeatures");
                    log("OK", "ConsumerFeatures restaurado.");
                },
                Execute = (log, snap) =>
                {
                    SetDword(Registry.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\CloudContent", "DisableWindowsConsumerFeatures", 1, log);
                    SetDword(Registry.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager", "SilentInstalledAppsEnabled", 0, log);
                    SetDword(Registry.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager", "SubscribedContent-338388Enabled", 0, log);
                    SetDword(Registry.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager", "SubscribedContent-338389Enabled", 0, log);
                    log("OK", "Instalacao silenciosa de apps patrocinados bloqueada.");
                }
            });

            return list;
        }

        public static void FreeRamNow(Action<string, string> log)
        {
            int cleaned = 0;
            foreach (var proc in Process.GetProcesses())
            {
                try
                {
                    if (EmptyWorkingSet(proc.Handle))
                        cleaned++;
                }
                catch { }
            }
            log("OK", string.Format("Memoria Working Set liberada em {0} processos ativos!", cleaned));
        }

        public static void DisableWindowsDefender(Action<string, string> log, HardwareSnapshot snap)
        {
            if (snap.IsTamperProtectionOn)
            {
                log("AVISO", "A 'Protecao contra Violacao' (Tamper Protection) ainda esta ATIVA! Desligue-a em Seguranca do Windows para o bloqueio do Defender surtir efeito completo.");
            }

            SetDword(Registry.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows Defender", "DisableAntiSpyware", 1, log);
            SetDword(Registry.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows Defender", "DisableAntiVirus", 1, log);
            SetDword(Registry.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows Defender\Real-Time Protection", "DisableRealtimeMonitoring", 1, log);
            SetDword(Registry.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows Defender\Real-Time Protection", "DisableBehaviorMonitoring", 1, log);
            SetDword(Registry.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows Defender\Real-Time Protection", "DisableOnAccessProtection", 1, log);
            SetDword(Registry.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows Defender\Real-Time Protection", "DisableScanOnRealtimeEnable", 1, log);

            try
            {
                using (var runKey = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Run", true))
                {
                    if (runKey != null && runKey.GetValue("SecurityHealth") != null)
                    {
                        runKey.DeleteValue("SecurityHealth", false);
                    }
                }
            }
            catch { }

            log("OK", "Politicas de desativacao do Windows Defender aplicadas! Reinicie o PC para encerrar o MsMpEng.exe.");
        }

        public static void EnableWindowsDefender(Action<string, string> log)
        {
            try
            {
                Registry.LocalMachine.DeleteSubKeyTree(@"SOFTWARE\Policies\Microsoft\Windows Defender", false);
                using (var runKey = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Run", true))
                {
                    if (runKey != null)
                    {
                        runKey.SetValue("SecurityHealth", @"%windir%\system32\SecurityHealthSystray.exe", RegistryValueKind.ExpandString);
                    }
                }
                log("OK", "Politicas do Windows Defender removidas. Reinicie o PC para reativar a protecao.");
            }
            catch (Exception ex)
            {
                log("ERRO", "Erro ao reativar Defender: " + ex.Message);
            }
        }
    }
}
