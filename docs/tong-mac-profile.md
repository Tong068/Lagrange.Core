# MacQQ 7.0.3 / 54395 profile 来源

本适配固定普通 x64 安装包，使用 Tong.sign 的
`macos-x64-7.0.3-54395` / `macos-fixed-no-hit-v1`。
这些静态证据说明编码和字段来源；不等于真实 QQ 服务器接受。

| BotAppInfo 字段 | 值 | 固定版本来源 |
| --- | --- | --- |
| Qua | V1_MAC_NQ_7.0.3_54395_GW_B | major.node 固定字符串；Tong SDK 常量 |
| CurrentVersion | 7.0.3-54395 | package.json；major.node 0x748699 的版本 getter |
| Os / VendorOs | Mac / mac | wrapper 0x68F548、0x6A5432 的 Mac 平台；WtLogin 平台标识 |
| Kernel | 22.6.0 | native NTLoginAppInfo.version 接收 JS `platVer=os.release()`；对应 Tong 自有 macOS 13.7.8 profile 的 Darwin kernel release |
| AppId | 1600001602 | wrapper 0x6AF33A、0x6CE154、0x68F548 |
| SubAppId | 537403747 | major 普通包 appid selector → initConfig.appid → wrapper 可选 appid override |
| SsoVersion | 5 | wrapper app configuration +40；QR TLV 0x35/0x66 消费相同值 |
| AppClientVersion | 13172 | wrapper app configuration +48，0x3374；不是 build 54395 |
| PtVersion | 2.0.0 | wrapper 0x6AF33A、0x6CE154 |
| PackageName / ApkSignatureMd5 | com.tencent.qq / 其 UTF-8 字节 | wrapper app configuration +80；保留该协议字段的实际字节语义 |
| SdkVersion / SdkBuildTime | nt.wtlogin.0.0.1 / 0 | wrapper 0x67B98A |
| MainSigMap / SubSigMap | 169742560 / 0 | wrapper 0x67B98A |
| MiscBitMap | 12058620 | wrapper 0x67B98A 的登录请求 |
| QrCodeMiscBitMap / QrCodeTlvVersion | 32764 / 0 | wrapper 0x67F977 的 QR TLV 0x1D；与登录 bitmap 分开 |

`Kernel` 的属性名沿用 Lagrange，但 Mac NT 登录发送的是 kernel release 字符串。
major 的 module 41315 导出 `ZO`，getter 在 0x746EE7 读取 context slot4；
模块初始化 0x7477B3 附近调用 constant[0x19]=`release` 并写入 slot4。
登录 init 的 constant[0x14]=`ZO`、constant[0x15]=`platVer`，0x249E40
附近完成赋值。wrapper 0x6A5432 把 platVer 放入 +112，0x67DFA4
写到 NTLoginAppInfo 字段1。Darwin 22.6.0 的上游版本依据为
[Apple XNU MasterVersion](https://github.com/apple-oss-distributions/xnu/blob/xnu-8796.141.3/config/MasterVersion)。
这是模拟设备 profile 的环境版本，不读取 Linux 宿主的 kernel。

SubAppId 不来自 User-Agent。major module79571 在 0x748118 的常量池将
`j3` 关联到 0x748474 的 getter，该 getter 读取 slot3。模块初始化
0x748FD2 将 0x748704 的 selector 放入 slot3。selector 的字节码
0x74877F..0x748795 相当于 `(isAppStore=false) =>
(isAppStore ? "537403748" : "537403747") || ""`。
登录 init 0x2498C3 常量池明确含 `isAppStore`、`j3`、`appid`；
0x249E30 附近调用 selector 并存入 appid。普通 package.json 没有
`isAppStore`，取 false 分支。wrapper 0xA1FB34 读取 appid，0x69C976、
0x68F7EC 复制配置，0x6AF33A/0x6CE154 转换其十进制字符串。
native fallback 537296002 不用于此安装包。

Mac 的默认需签名集合是 wrapper 0x6ED404 的101项与
`libsecO3GetSecurityCmdList`（0x30780A9）返回的155项合并，共162项。
SDK 表由 0x309250F 初始化；本实现独立存入 `TongMacCommands.Required`。
短/长分类另取 Tong `command_sets.rs`；短表本身不使一个命令成为必签命令。
认证 GetSecConf 返回的命令追加到默认集合。feature24=1 的短分支28字节，
其他已支持长分支96字节；feature24=0 的 bypass 不冒充签名。

静态输入 SHA256：

- wrapper.node x64：`0e4394e79de45ae6a9fef3c1c5cf99a22d91b1ae4c95e435f2f2f118b1c47738`
- major.node：`b44b0b92b0a2f1a9509bda7cbf6967345023febdc3317dd3020b60794a5a1bfe`

分析只读取本地固定文件，未连接 Mac。major 的 serialized object/back-reference
解析器仅保存在本轮私有证据中，未执行 QQ 字节码，未进入客户端、签名服务或镜像。
