# CoffeeKiosk

自助咖啡机系统，实现选择饮品、定制报价、下单、模拟支付、制作与取杯。支付宝沙箱留作后续接入，当前无需商户账号。

## 项目结构

~~~mermaid
flowchart LR
    C[CoffeeKiosk.Client · Vue 3] -->|HTTP API| S[CoffeeKiosk.Server · ASP.NET Core]
    S --> DB[(SQLite)]
    S --> Pay[模拟收银台]
    S --> Brew[咖啡机桩]
    T[CoffeeKiosk.Test · xUnit] --> S
~~~


## 快速部署

在仓库根目录发布，然后进入发布目录启动。需要 .NET 11 SDK、Node.js 22.17、npm 和本机 HTTPS 证书。发布时自动构建前端。

~~~powershell
dotnet publish CoffeeKiosk.Server -c Release -o artifacts/release
Set-Location artifacts/release
.\CoffeeKiosk.Server.exe
~~~

打开 [咖啡机](http://localhost/)，选择饮品后点击“打开模拟收银台”完成演示。HTTP 80 和 HTTPS 443 监听所有 IPv4 网卡，模拟付款仅限可信网络。SQLite 首次运行时自动初始化。

## 软件工程实践

[需求分析](docs/01-需求分析.md) · [体系结构](docs/02-体系结构.md) · [详细设计](docs/03-详细设计.md) · [界面设计](docs/04-界面设计.md) · [编码实现](docs/05-编码实现.md) · [测试与验收](docs/06-测试与验收.md) · [部署与演化](docs/07-部署与演化.md)

## 许可证

[MIT](LICENSE)

