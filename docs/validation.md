# 验证范围

本仓库的自动检查区分以下范围，不能把合成回调当作 QQ 登录成功。

## 离线算法与状态机

签名算法和 LoginSigner 状态机属于独立 Tong.sign 仓库，其 Linux CI 已通过相应离线测试。
本次 Lagrange 容器交付不重写算法、不加载 wrapper.node、不改变 `fixed-zero-v1`。

## HTTP 与 Lagrange 适配

`tests/Tong.Adapter.Tests` 复用原有 16 组离线检查，包括真实 Milky source-generated JSON、
明确的 QR/密码/验证码操作、实际 SsoPacker 字节层、签名失败阻断、安全请求不递归签名、
派发/超时/迟到响应匹配、验证策略，以及 WebSocket/SSE/WebHook 临时消息过滤。
原有 `Lagrange.Core.Test` 保留并在 CI 执行。

容器检查在 `--network none` 下运行，测试引用的 Lagrange DLL 来自最终镜像。
另执行两次真实入口启动：本地合成 HTTP fixture 验证生命周期创建请求、配置账号和 Bearer 认证，
返回明确的 401 后检查进程拒绝继续登录；第二次启动使用新目录，保留且不读取旧合成 keystore。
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
