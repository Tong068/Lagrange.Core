# 验证范围

本仓库的自动检查区分以下范围，不能把合成回调当作 QQ 登录成功。

## 首次镜像发布记录

[CI #46459731992](https://github.com/Tong068/Lagrange.Core/actions/runs/46459731992) 全部通过，
源码提交为 `6b321a51b73a3b5584c1b12f8f51e5ee385254a2`。
Windows 本地构建、16 组适配检查、61 个 Core 测试通过；Ubuntu 24.04 上重复检查通过。
linux/amd64 镜像内另通过包含启动入口检查的 18 组检查；缺少运行时令牌会拒绝启动。
同一已测试镜像发布到 `ghcr.io/tong068/lagrange.milky` 的 `latest`、`master` 和提交标签。
GHCR digest：`sha256:84acbde619d4ef2fc693815c4664d96ed169f911d75e3a2740ab0c2f17642571`。
包关联本仓库，目前为 private。上述首轮版本不包含后续快捷登录扩展。

## 普通 A1 快捷登录扩展

适配代码和签名服务源码共同采用 Tong.sign 提交
`8d26cb764f05c46561322b6f094018e4b3d7dcd6` 的 `easy` flow 和 `easy_login` 操作。
该服务版本的离线 Windows Rust 54 个测试、Linux x64 55 个测试均通过；本地 .NET
22 组离线检查和原 Core 61 个测试通过。Windows 本地 Rust HTTP 加 .NET 联调 25 组通过，
Linux HTTP 演练生成三次真实算法签名并拒绝伪造安全响应。
这些回调均为合成材料，真实 QQ 快捷登录仍未验证。
后续还增加了 graceful logout 的 owner 释放断言。

[CI #46467319106](https://github.com/Tong068/Lagrange.Core/actions/runs/46467319106)
在提交 `9911c79fb3c1d1ca92c5634865f4f7a9f3fcb193` 上通过：
Core 61 个测试、适配离线 23 组、最终 linux/amd64 容器内 26 组检查。
镜像发布到 `ghcr.io/tong068/lagrange.milky` 的 `latest`、`master`、
`sha-9911c79fb3c1d1ca92c5634865f4f7a9f3fcb193`，
digest 为 `sha256:431cbefec1a26b88f7b1816d8ce4d62aa055025d35ebae3e2e8fb63c65f92029`。
本次通过 `workflow_dispatch` 运行；工作流同时配置 master push 自动构建。
配套 [Tong.sign CI #46465925815](https://github.com/Tong068/Tong.sign/actions/runs/46465925815)
也已通过并发布 `8d26cb7` 的 `latest`，digest 为
`sha256:30be897b0492b3806513192a862ce8de4b9c2849ebd3dbf4b37d0e722f7d277c`。

## 离线算法与状态机

签名算法和 LoginSigner 状态机属于独立 Tong.sign 仓库，其 Linux CI 已通过相应离线测试。
本次 Lagrange 容器交付不重写算法、不加载 wrapper.node、不改变 `fixed-zero-v1`。

## HTTP 与 Lagrange 适配

`tests/Tong.Adapter.Tests` 复用原有 16 组离线检查，并添加普通快捷登录检查，包括真实 Milky source-generated JSON、
明确的 QR/密码/验证码操作、实际 SsoPacker 字节层、签名失败阻断、安全请求不递归签名、
派发/超时/迟到响应匹配、验证策略，以及 WebSocket/SSE/WebHook 临时消息过滤。
原有 `Lagrange.Core.Test` 保留并在 CI 执行。

容器检查在 `--network none` 下运行，测试引用的 Lagrange DLL 来自最终镜像。
另执行三次真实入口启动：首次二维码、保留同 GUID/A1 的快捷登录，以及显式 fresh 归档后新登录。
本地合成 HTTP fixture 验证生命周期创建请求、配置账号和 Bearer 认证，
返回明确的 401 后检查进程拒绝继续登录，且不删除或覆盖旧合成 keystore。
生产镜像不带 fixture 或测试程序，不能通过生产 HTTP 接口安装它们。
容器使用真实命名卷、非 root 用户和只读根文件系统进行检查。

当前工作流没有访问私有 Tong.sign 源码或镜像的跨仓库凭据，故不在这里重复 Rust 服务联调；
对应 18 组真实 HTTP/适配检查已在
[Tong.sign CI](https://github.com/Tong068/Tong.sign/actions/runs/46454375823) 通过。
新的工作流及发布结果见 [Actions](https://github.com/Tong068/Lagrange.Core/actions/workflows/milky-docker.yaml)。

## 官方隔离客户端观测

本次未进行。未读取其他 QQ 进程、真实签名样本或登录状态。

## 独立 Lagrange 到 QQ 服务端验证

本次未进行真实登录、扫码、验证码、短信、新设备确认或长时间在线回归。
真实登录仍需部署者按本次 QQ 服务端提示完成；容器启动和合成测试不等于这些步骤已通过。
