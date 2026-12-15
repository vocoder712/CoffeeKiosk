# CoffeeKiosk

自助咖啡机系统，实现选择饮品、定制报价、下单、支付宝当面付沙箱、制作与取杯。

## 项目结构

~~~mermaid
flowchart LR
    C[CoffeeKiosk.Client · Vue 3] -->|HTTP API| S[CoffeeKiosk.Server · ASP.NET Core]
    S --> DB[(SQLite)]
    S --> Pay[支付宝沙箱或模拟收银台]
    S --> Brew[咖啡机桩]
    T[CoffeeKiosk.Test · xUnit] --> S
~~~

## 快速部署

打开 [GitHub Releases](https://github.com/vocoder712/CoffeeKiosk/releases)，在同一版本的 **Assets** 中下载 `SHA256SUMS` 和下表中对应的一个压缩包。发布包已包含前端和 .NET 运行时，解压即可安装，无需安装 SDK、Node.js 或数据库服务。

| 目标平台 | 如何确认架构 | 下载文件 |
| --- | --- | --- |
| Windows x64 | 设置 → 系统 → 系统信息，查看系统类型 | `CoffeeKiosk-win-x64.zip` |
| Linux x64 | `uname -m` 输出 `x86_64` | `CoffeeKiosk-linux-x64.tar.gz` |
| Linux ARM64 | `uname -m` 输出 `aarch64` | `CoffeeKiosk-linux-arm64.tar.gz` |

服务同时监听所有网卡的 `[::]:80` 和 `[::]:443`。启动前请确保两个端口空闲，即使只用 HTTP 也要准备 HTTPS 证书。以下命令使用本机演示用的自签名证书，仅适用于可信网络。正式部署请按 [Kestrel 证书配置](https://learn.microsoft.com/aspnet/core/fundamentals/servers/kestrel/endpoints#configure-https)使用受信任的证书。

### Windows x64

**首次安装**　在下载目录打开 PowerShell，运行 `Get-FileHash .\CoffeeKiosk-win-x64.zip -Algorithm SHA256`。将结果与 `SHA256SUMS` 中同名文件的校验值核对，一致后解压并为当前用户创建证书。

~~~powershell
Expand-Archive .\CoffeeKiosk-win-x64.zip -DestinationPath "$HOME\CoffeeKiosk"
New-SelfSignedCertificate -DnsName localhost -CertStoreLocation Cert:\CurrentUser\My
~~~

**启动**　每次在 PowerShell 中执行以下命令。

~~~powershell
Set-Location "$HOME\CoffeeKiosk"
.\CoffeeKiosk.Server.exe `
  --Kestrel:Certificates:Default:Subject=localhost `
  --Kestrel:Certificates:Default:Store=My `
  --Kestrel:Certificates:Default:AllowInvalid=true
~~~

### Linux x64 和 ARM64

**首次安装**　以下以 Ubuntu 24.04 为例。进入下载目录，运行 `sha256sum --check --ignore-missing SHA256SUMS`，确认所选压缩包校验通过。安装[系统依赖](https://learn.microsoft.com/dotnet/core/install/linux-ubuntu-install#dependencies)并创建安装目录。

~~~bash
sudo apt update
sudo apt install ca-certificates libc6 libgcc-s1 libgssapi-krb5-2 libicu74 libssl3t64 \
  libstdc++6 tzdata zlib1g openssl libcap2-bin
mkdir -p "$HOME/CoffeeKiosk"
~~~

按架构选择一条解压命令。

- **x64**　`tar -xzf CoffeeKiosk-linux-x64.tar.gz -C "$HOME/CoffeeKiosk"`
- **ARM64**　`tar -xzf CoffeeKiosk-linux-arm64.tar.gz -C "$HOME/CoffeeKiosk"`

两个平台都执行以下命令，为程序授予[绑定低端口的权限](https://man7.org/linux/man-pages/man7/capabilities.7.html)并生成本机证书。

~~~bash
cd "$HOME/CoffeeKiosk"
sudo setcap cap_net_bind_service=+ep ./CoffeeKiosk.Server
openssl req -x509 -newkey rsa:2048 -noenc -days 365 -subj "/CN=localhost" \
  -addext "subjectAltName=DNS:localhost" -keyout localhost.key -out localhost.crt
~~~

**启动**　每次以普通用户执行以下命令。

~~~bash
cd "$HOME/CoffeeKiosk"
./CoffeeKiosk.Server \
  --Kestrel:Certificates:Default:Path=localhost.crt \
  --Kestrel:Certificates:Default:KeyPath=localhost.key
~~~

### 运行与停止

1. 保持终端开启，看到 `Now listening on` 后打开 [咖啡机首页](http://localhost/)。页面显示饮品菜单即表示启动成功。
2. 选择饮品、定制并下单。未配置支付宝沙箱时，点击「打开模拟收银台」完成付款。要用沙箱客户端扫码，请按[沙箱配置与验收](docs/08-支付宝沙箱.md)填写当前用户文档目录下的 `CoffeeKiosk/config.json`，然后重启服务。
3. 在终端按 `Ctrl+C` 停止服务。下次只需执行对应平台的启动命令。SQLite 会在首次运行时创建 `coffee.db`，请始终从同一安装目录启动，以保留订单记录。

## 从源码构建

在 Windows 上安装 .NET 11 SDK、Node.js 22.17 和 npm，并准备好本机 HTTPS 证书。在仓库根目录执行以下命令，发布过程会自动安装前端依赖、检查 TypeScript 类型并构建 Vue 客户端。

~~~powershell
dotnet publish CoffeeKiosk.Server -c Release -o artifacts/release
Set-Location artifacts/release
.\CoffeeKiosk.Server.exe
~~~

启动后按上面的[运行与停止](#运行与停止)步骤体验下单和付款。源码构建的订单数据库位于 `artifacts/release`。

## 软件工程实践

[需求分析](docs/01-需求分析.md) · [体系结构](docs/02-体系结构.md) · [详细设计](docs/03-详细设计.md) · [界面设计](docs/04-界面设计.md) · [编码实现](docs/05-编码实现.md) · [测试与验收](docs/06-测试与验收.md) · [部署与演化](docs/07-部署与演化.md)

## 许可证

[MIT](LICENSE)

