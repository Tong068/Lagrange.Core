# Tong.sign 适配范围与来源

本 fork 基于 `LagrangeDev/Lagrange.Core` 提交
`e1bd4baa16fa86ef000154e3eecb7816a29b63a7`，保留其历史和原有文档。
22 个适配源码文件及离线测试来自 `Tong068/Tong.sign` 提交
`8d26cb764f05c46561322b6f094018e4b3d7dcd6` 的 `adapters/lagrange`；
初始适配版本为 `9361df21170f0a7f9beed1eebd7e2ecc59413972`。
[来源清单](tong-adapter-source.json) 记录上游 SHA-256、来源 overlay SHA-256 和统一 LF 后的 SHA-256；
Git 换行转换可能使本仓库文件原始字节与来源 overlay 不同。部署文件与容器测试在本 fork 新增。
运行和构建都不依赖 `F:\备份\SnowLuma.sign`、其他本地 checkout 或另一个 Lagrange 服务。

## 协议基线

| 项目 | 固定值 |
| --- | --- |
| 平台 | LinuxQQ 3.2.35-54395 x64 |
| profile | `linux-x64-3.2.35-54395` |
| QUA | `V1_LNX_NQ_3.2.35_54395_GW_B` |
| AppId / SubAppId | `1600001615` / `537403759` |
| SsoVersion / AppClientVersion | `19` / `54395` |
| wrapper SHA-256 | `dc5209e20002735e31a20c9cded0a807d1db4779277dec66c9221ea28a870328` |
| 检测策略（Tong.sign） | `fixed-zero-v1`，flags=0、18 槽全零 |

`TongLifecycle=true` 注入 `TongSignProvider`；未指定 AppInfo 时使用完整 `Profile54395`，
自定义 AppInfo 会逐项校验。不能只修改 QUA 来伪装其他客户端版本。
此 fork 不包含签名算法或 QQ 原生组件；签名服务独立部署，生命周期状态在 Tong.sign 内。

## 接入调用链

Lagrange 负责密码、协议加密、连接、包封装、响应解码、验证码交互和 QQ 票据。
Tong.sign 负责签名材料、SDK 状态、安全响应认证和已实现的签名生命周期。
标准签名请求仍为 `POST /api/sign/sec-sign`；明确的操作、连接代次、派发及结果回调通过
`/api/tong/v1` 扩展传递。访问令牌来自 `Lagrange.Protocol.Signer.Token`。

`WtExchangeLogic` 创建长期 owner；`TongLoginBridge` 按实际事件区分 key exchange、密码首次/继续、
二维码获取/轮询等操作；`PacketContext` 对完整、不可变正文签名，然后按真实连接写出 frame，
通知派发、超时或匹配响应。签名失败抛错，不能变成无签名发送。
登录成功后显式 `initialize_account`，安全请求直接发送 `prepare_security` 返回的
command/body/signature，绕过普通 provider 再签名，匹配响应交回 `complete_security`。
登录成功或验证码通过不等于安全 token 已认证。

HTTP 扩展字段、顺序和错误定义维护于
[Tong.sign HTTP 协议](https://github.com/Tong068/Tong.sign/blob/master/docs/http-protocol.md)。
标准 stock HttpSigner 缺少生命周期信息，不能仅修改签名 URL 来替代本适配。

## 已有边界

- 普通二维码的非零配置账号只是提示，不自动变为 AccountPush 或已初始化 SDK。
- stock 固定提交的 Linux NT 短信/上行短信/AccountPush 没有完整编解码与交互；
  原始桥接 API 需要调用方提供真实正文及 decoder，不补造协议材料。
- 旧票据登录与 EasyLogin 使用独立的生命周期映射，不能沿用密码首次登录状态。
- 普通 A1 快捷登录使用独立 `easy` flow 和 `easy_login` 操作。保留本地 QQ 票据，
  签名侧从 LoginService SDK 重新开始，经 KeyExchange、EasyLogin 成功、显式账号初始化和安全响应认证。
  D2/A2 不会直接触发 Online；缺 A1、缓存账号不符或缺 NT UID 会拒绝。
- EasyLogin 的异常设备继续仍不支持：stock 路径未转交本次确认的
  `UnusualDeviceCheckSucceedSig`，必须显式选择新的登录流程，不能补造证明。
- 超时保留 Unknown，不自动重发；自动重连和自动重登在容器配置中关闭。
- Milky 当前 schema 只定义好友和群消息，临时会话消息在三个事件出口过滤；
  其他受支持类型的转换异常仍报告。

## 本地构建与测试

使用 .NET SDK 10.0.404：

```bash
dotnet build Lagrange.Milky/Lagrange.Milky.csproj -c Release -p:PublishAot=false -p:IsAotCompatible=false
dotnet test Lagrange.Core.Test/Lagrange.Core.Test.csproj -c Release -p:PublishAot=false -p:IsAotCompatible=false
dotnet run --project tests/Tong.Adapter.Tests/Tong.Adapter.Tests.csproj -c Release \
  -p:PublishAot=false -p:IsAotCompatible=false
```

测试程序还保留可选的本地真实 Rust HTTP 联调入口：在上述命令末尾追加
`-- http://127.0.0.1:18080/api/ "$TONG_ACCESS_TOKEN"`。
测试只使用合成正文与本地连接；不需要真实账号、密码、二维码或短信。

## 快捷登录静态核对

子代理使用 IDA 核对了上述 SHA-256 的 wrapper（image base 0）：
`quickLoginWithUin 0x34a2e40 → InnerQuickLogin 0x34a3450 → QuickLogin 0x3487700`
`→ SendEasyLoginRequest 0x3487b90`。响应入口为 `0x348a560 → 0x348ad10`，
登录密钥检查为 `0x3488c40`；异常设备继续 `0x348be90` 与普通 EasyLogin 是不同路径。
这些地址仅适用于本文件记录的二进制，不代表进行了真实 QQ 快捷登录验证。
