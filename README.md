# WIN11 OPTIMIZER PRO — Universal Edition

Otimizador completo, portátil e de código aberto para **Windows 11** (compatível com qualquer hardware **AMD, NVIDIA ou Intel**), desenvolvido em C# (.NET Framework 4.x) sem dependências externas.

---

## ⚠️ Aviso Importante sobre Antivírus / Windows Defender

Ao baixar ou executar o `OtimizadorWin11.exe`, o **Windows Defender** (ou outro antivírus) pode exibir um alerta ou enviar o arquivo para a quarentena (**falso positivo**).

**Por que isso acontece?**
1. O executável é compilado localmente **sem assinatura digital paga** (EV Code Signing).
2. O aplicativo possui funções legítimas que alteram chaves protegidas do Registro (`SeTakeOwnershipPrivilege`), aplicam políticas para **desativar o Windows Defender** (`DisableAntiSpyware`, `DisableRealtimeMonitoring`) e **varrem o Editor de Registro** no Desinstalador Pro.

**Como usar sem bloqueio:**
- Antes de baixar/executar, adicione a pasta onde o `OtimizadorWin11.exe` ficará salvo às **Exclusões do Windows Defender** (*Segurança do Windows > Proteção contra vírus e ameaças > Gerenciar configurações > Exclusões*).
- Caso o SmartScreen exiba a tela azul *"O Windows protegeu o computador"*, clique em **Mais informações > Executar assim mesmo**.

---

## 🚀 Principais Recursos

### 1. Perfis Inteligentes (1 Clique)
- **Modo Gamer:** Máximo desempenho, baixa latência de rede (`Nagle`/`NetworkThrottling`), prioridade MMCSS para jogos e redução agressiva de processos/RAM mantendo Xbox/Game Pass, Store, controles/joysticks e WSL2/Docker intactos.
- **Modo Equilíbrio:** Foco em desempenho e economia mantendo impressora (`Spooler`), Wi-Fi/Bluetooth e busca do Windows ativos.
- **Modo Extremo:** Seleciona todos os ajustes para atingir o menor consumo possível de processos e memória RAM.

### 2. Otimizações Profundas & Transparência Total
- **Detecção em Tempo Real (`✓ Aplicado`):** Ao abrir em qualquer PC, o app verifica o Registro e os Serviços daquela máquina e marca o que já está aplicado.
- **Explicação + Reversão:** Ao clicar em qualquer item, abre um card mostrando **O que desativa/apaga** e **O que para de funcionar**, com botão **`Reverter para Padrão`**.
- **Agrupamento de `svchost.exe` (`SvcHostSplitThresholdInKB`):** Reduz ~40–60 processos redundantes com elevação automática de posse no Registro.
- **Chrome & Edge:** Bloqueia execução em segundo plano e ativa `HighEfficiencyModeState = 1` (Economia de Memória no Chrome).
- **Energia & GPU:** Desativa hibernação (`powercfg -h off`), suspensão, desligamento de monitor, PCIe ASPM, ativa HAGS e limpa telemetria AMD/NVIDIA.
- **Windows Defender:** Guia integrado para desligar a *Proteção contra Violação* e desativar/reativar o Defender via políticas.
- **Exportar Relatório `.txt`:** Gera um relatório completo com hardware, lista do que está aplicado (`[OK]`), não aplicado (`[--]`) e log da sessão.

### 3. Desinstalador Pro (Estilo Revo Uninstaller)
- Lista todos os programas instalados com **ícone real**, **publicador**, **versão** e **tamanho**.
- **Desinstalar + Buscar Sobras:** Executa o desinstalador oficial do programa e, ao finalizar, faz uma varredura profunda buscando vestígios deixados para trás:
  - **Pastas residuais:** `Program Files`, `Program Files (x86)`, `AppData\Roaming`, `AppData\Local`, `ProgramData` e `Menu Iniciar`.
  - **Editor de Registro:** chaves em `HKCU\Software`, `HKLM\SOFTWARE`, `WOW6432Node`, além de entradas em `MuiCache`, `AppCompatFlags\Compatibility Assistant\Store`, `FeatureUsage\AppSwitched` e chaves `Run` de inicialização.
- Permite revisar e apagar todas as sobras selecionadas com um clique.

### 4. Analisador de Disco
- Seleciona qualquer unidade (`C:\`, `D:\`, `E:\`, etc.), calcula o tamanho real das pastas em paralelo com barra de progresso e ordena do **mais pesado para o mais leve**.
- **Classificação por cores:**
  - 🟢 **Verde (`PODE APAGAR SEM MEDO`):** `$Recycle.Bin`, `Windows.old`, `hiberfil.sys`, `Temp`, `Prefetch`, `CrashDumps`.
  - 🔴 **Vermelho (`NÃO APAGAR (Sistema)`):** `Windows`, `System32`, `WinSxS`, `Boot`, `EFI`, `pagefile.sys`, `swapfile.sys`.
  - 🟡 **Amarelo (`CUIDADO (Dados/Apps)`):** pastas de programas, jogos e arquivos pessoais.
- **Navegação por pastas:** Dê **duplo clique** em qualquer pasta para entrar nela e use **`Voltar`** para subir de nível, além do botão **`Ver Resumo`**.

### 5. Ferramentas ao Vivo
- **Processos Ativos:** Top 25 processos consumindo mais RAM no momento, com opção de encerrar e botão **`Liberar RAM`**.
- **Inicialização (Startup):** Visualiza e remove programas configurados em `HKCU` e `HKLM` (`Run`).

---

## 🛠️ Como Compilar pelo Código-Fonte

1. Abra o PowerShell na pasta do projeto.
2. Execute:
```powershell
powershell -ExecutionPolicy Bypass -File .\build.ps1
```
O executável **`OtimizadorWin11.exe`** será gerado na raiz da pasta.
