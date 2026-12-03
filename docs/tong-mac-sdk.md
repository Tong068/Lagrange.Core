# Tong.sign Mac SDK 与实际 Lagrange/Milky 路径

本路径固定普通 x64 MacQQ 7.0.3 / 54395，使用独立 `TongMacSignProvider`、
`/api/tong/macos/v1` 和 Tong 的 `LoginSigner<MacSdk>` owner。
profile 来源见 [字段及静态证据](tong-mac-profile.md)，源码哈希见
[Mac 来源清单](tong-mac-source.json)。Linux 的 `TongLifecycle`、48字节签名及
原有来源清单继续独立保留。Mac 的策略是 `macos-fixed-no-hit-v1`。

## 配置与启动

完整配置为 [appsettings.mac.docker.json](../deploy/appsettings.mac.docker.json)。
选择 `Platform=MacOS`、`TongMacSdk=true`、`TongLifecycle=false`，不设置 ProxyUrl。
`DeviceId` 是应用自有稳定标签，只允许 ASCII 字母、数字、下划线、连字符，长度1–128。
不要让两个运行实例同时拥有同一标签。`AppInfo` 建议省略，使用已核实固定字段；
提供自定义 AppInfo 时逐字段严格校验，不匹配在 QQ 请求前失败。
BaseUrl 仅接受 origin 或 `/api/`，均规范为一个 `/api/`。

直接运行（.NET 10 SDK；配置放在当前目录的 appsettings.json）：

```powershell
$env:Lagrange__Protocol__Signer__Token = '<your Tong access token>'
$env:Milky__AccessToken = '<your Milky API token>'
dotnet run --project F:\备份\Lagrange.Core\Lagrange.Milky\Lagrange.Milky.csproj -c Release -p:PublishAot=false -p:IsAotCompatible=false -- --no-stdin
```

Docker 从本仓库根目录构建；已有 Linux 默认配置不变，Mac 配置显式挂入：

```sh
docker build -f Lagrange.Milky/Resources/Dockerfile -t lagrange-milky:mac-local .
install -d -m 0700 mac-data
cp deploy/appsettings.mac.docker.json mac-data/appsettings.json
chmod 0600 mac-data/appsettings.json
sudo chown -R 1654:1654 mac-data
# 在已有专用网络中启动 Tong.sign，网络别名 tong-sign，持久化其 /app/.private。
# TONG_ACCESS_TOKEN 与 MILKY_ACCESS_TOKEN 由操作者安全设置，示例不内置凭据。
docker run --name milky-mac --network tong-local \
  --cpus 2 --memory 512m --pids-limit 128 \
  -p 127.0.0.1:3000:3000 -v "$PWD/mac-data:/data" \
  -e "Lagrange__Protocol__Signer__Token=$TONG_ACCESS_TOKEN" \
  -e "Milky__AccessToken=$MILKY_ACCESS_TOKEN" \
  -e LAGRANGE_LOGIN_MODE=resume lagrange-milky:mac-local
```

也可使用 [双服务 Compose](../deploy/compose.mac.yaml)。先在 Tong.sign 仓库运行
`docker build -t tong-sign:mac-local .`，设置 `TONG_SIGN_IMAGE=tong-sign:mac-local`、
`TONG_ACCESS_TOKEN`、`MILKY_ACCESS_TOKEN`，然后在 Lagrange 仓库执行
`docker compose -p my-tong-mac -f deploy/compose.mac.yaml up --build`。
Compose 会创建项目专属网络和两个持久卷，宿主端口仅绑定loopback。
停止使用 `docker compose -p my-tong-mac -f deploy/compose.mac.yaml down`，保留卷；
不要加 `-v`，否则会删除本应用的持久化身份和票据。先编辑公开JSON中的DeviceId和登录配置。

首次默认走 QR；`Login.Uin` 可指定预期账号，0表示首次确认时绑定。
密码登录通过 `Lagrange__Login__Uin` 和 `Lagrange__Login__Password` 设置。
已有有效 A1 的缓存优先 EasyLogin。不要把密码或 QR 材料写入版本库或报告。

## 身份与持久化

SDK 新建并返回 GUID，客户端将它与 DeviceId/profile 一起存入 keystore，
首次 QQ 请求前即落盘。Linux 文件为0600；SDK目录0700，文件0600。
Milky 使用临时文件、fsync、原子替换，保留既有缓存直至新文件完整写入。
文件命名沿用配置的 Login.Uin（例如0.ks）；首次扫码后不要直接改配置账号导致换文件。

重启同时保留 Milky `/data` 和 Tong `/app/.private`。每次新建进程内 context，
重新声明身份并检查 SDK token readiness；QQ A1/D2/A2 缓存不是 SDK恢复或认证证明。
旧 Linux/未绑定缓存、GUID/标签/profile不一致、预期账号不一致均拒绝。
需要独立新设备时显式设置 `LAGRANGE_LOGIN_MODE=fresh`，入口脚本先把旧 session
目录移到 `/data/sessions/previous.*/session`，不删除旧文件。改变 SDK DeviceId 时
也应使用这个显式新建流程；不要手工改 GUID 或向服务导入 token。

## 调用与登录生命周期

PacketContext 的 Mac 分支调用实际 ServiceContext 序列分配器、SSO/ServicePacker、
SocketContext/ClientListener。冷态 GetSecConf/getToken 精确携带 SDK返回的 command、
seq、body、sign、token、extra；专用发送路径不再签名，响应交回的是解包后的安全协议正文。
关联键包含 socket generation、seq、command和身份代次。超时、取消、断线留下未知结果；
旧/重复/跨连接响应被隔离，不能完成其他查询。

普通业务按 Mac 原生必签表及已认证配置追加表分类，owner准备好才签名。
短签名28字节含校验结构，长签名96字节含混淆后footer；均验证结构和精确长度。
不签名命令不调用普通 signer。身份变化先废弃旧回调，再让 SDK重取合适 token。
后台每10秒轮询 SDK调度；有效旧token刷新失败时的可用性由 SDK决定。

已接线入口：QR fetch/poll/确认后的 A1 登录；密码 KX/登录/验证码/新设备确认；
EasyLogin及 unusual-device确认。TLV0x3F proof传到对应续接服务，密码续接保留
本次生成的A1，结束后清零。未绑定的原始 wtlogin/trpc.login 请求拒绝，Android短信等
其他profile入口不在此Mac路径。回环测试验证了公开三类入口的实际初始包与续接编码；
并未模拟或宣称三类完整 QQ 登录成功。

成功登录仍须安全 token 就绪及 InfoSync 注册。登录失败/取消停止轮询并断开；
在线断线在 AutoReconnect 开启时重建安全状态、InfoSync，必要时仅在 AutoReLogin开启且
存在A1时执行有超时的 EasyLogin，不偷偷转 QR/密码。关闭释放owner和socket。

## 错误与恢复

| 错误 | 行为与处理 |
| --- | --- |
| TONG_MAC_PROFILE/CONFIGURATION_MISMATCH | 检查完整固定profile、MacOS与两个选择开关 |
| CACHE_BINDING_REQUIRED / DEVICE_IDENTITY_MISMATCH | 保留文件，恢复配对状态或显式fresh新建 |
| CACHE_PERMISSIONS | 操作者将自己的既有缓存权限设为0600 |
| AUTHENTICATED_TOKEN_UNAVAILABLE | 不发送需签名业务；SDK等待正常获取/刷新，不降级 |
| TRANSPORT_TIMEOUT_OUTCOME_UNKNOWN | 不报告已失败或成功；SDK待超时/连接重置退休查询 |
| MACOS_HTTP_OUTCOME_UNKNOWN | 同一键与相同正文重试；ReconcileAsync查询原操作结果，连接重建后继续 |
| CONTEXT_RECREATED_RECONNECT_REQUIRED | 服务重启的404已核实；新context保留设备身份，旧连接废弃 |
| LOGIN_ENTRY_UNSUPPORTED / PROOF_REQUIRED | 在发包前拒绝不具备接线或证明的入口 |
| HTTP429 LIMIT_REACHED | 服务幂等账本/资源配额耗尽，失败关闭；close仍释放设备锁。检查容量并有计划重启服务与客户端 |

日志不记录安全token、完整签名或HTTP鉴权。QR显示与票据文件属于用户的登录材料，
不要收集到公开诊断日志。

## 验证边界

`dotnet test Lagrange.Core.Test/Lagrange.Core.Test.csproj` 执行核心回归；
`dotnet run --project tests/Tong.Adapter.Tests -c Release -p:PublishAot=false -p:IsAotCompatible=false`
执行实际 provider/HTTP/SSO/socket/配置与Linux回归。
`--mac-http <base-url> <token-environment-variable-name>` 对真实生产Rust HTTP进行冷请求、
认证拒绝、禁止降级、GUID持久化验收。该负向联调不包含合成成功的token注入。
成功 ECDH/GCM/proof及刷新/重启认证由 Rust cfg(test) 测试独立验证。
2026-12-03：真实Lagrange socket的GetSecConf/getToken认证及token安装、QR响应已验证；
用户已确认扫码登录。Milky get_impl_info/get_login_info，以及no_cache=true的好友/群列表
查询均返回HTTP200、status=ok、retcode=0。用户的两次群消息请求因旧shell函数多追加一个
右花括号，在HTTP JSON解析阶段失败；修正函数后尚无发送结果或实际送达确认。
密码/缓存登录的完整真实QQ验收、消息接收、长期刷新及重连仍未验证。
官方客户端运行对照尚未执行；本轮未连接Mac。上述本地测试与真实QQ结果应分别报告。
