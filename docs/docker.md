# Tong 适配版 Lagrange.Milky Docker 部署

镜像：**`ghcr.io/tong068/lagrange.milky:latest`**。
源码：[Tong068/Lagrange.Core](https://github.com/Tong068/Lagrange.Core)。
本镜像包含 Tong.sign 生命周期 provider、实际收发调用点和临时消息转换修复。
它是 QQ 客户端，签名 API 仍由独立的 [Tong.sign](https://github.com/Tong068/Tong.sign) 提供。

要求 Linux **x86_64 / amd64** 和 Docker。镜像自带 .NET 10 运行时，无需在服务器安装 .NET、Rust 或 QQ。
本 fork 的镜像使用普通 managed Release；没有把 NativeAOT 或 arm64 当成本次交付能力。

## 直接运行

先启动 Tong.sign，取得其 `/api/` 地址和服务访问令牌。以下变量仅设置在你自己的服务器：

**快捷登录需要同时更新 Tong.sign 和本镜像。** 签名服务最早需
`8d26cb764f05c46561322b6f094018e4b3d7dcd6`（或更新的通过 CI 的镜像），
支持 `easy` flow / `easy_login` 操作。旧版本会返回 HTTP 400、业务码 1001、
`JSON_INVALID`，不会自动切换到其他登录方式。

```bash
export TONG_SIGN_URL='https://sign.example.com/api/' # 改成你的签名 API，保留 /api/
export TONG_ACCESS_TOKEN='替换为签名服务的同一访问令牌'
export MILKY_ACCESS_TOKEN="$(openssl rand -hex 24)" # 保存给调用 Milky 的机器人程序
export QQ_UIN='123456789' # 改成你的账号；普通二维码登录也允许填 0
```

`TONG_ACCESS_TOKEN` 与签名服务器完全一致，支持 **4–256 个不含空格的可打印 ASCII 字符**。
`MILKY_ACCESS_TOKEN` 用于访问 Milky 的 HTTP/WebSocket API，与签名服务令牌分别配置。
令牌通过环境变量注入，不写入镜像或默认配置文件。GHCR 包目前是私有的，首次拉取前
执行 `docker login ghcr.io`，使用有此包读取权限的 GitHub 用户名与
带 `read:packages` 权限的 PAT；不要把上述 API token 当作 GitHub PAT。

```bash
docker run -d \
  --name lagrange-milky \
  --platform linux/amd64 \
  --restart unless-stopped \
  --init \
  --stop-timeout 30 \
  -p 127.0.0.1:3000:3000 \
  -v lagrange-milky-data:/data \
  -e "Lagrange__Login__Uin=${QQ_UIN:?Set QQ_UIN first}" \
  -e "Lagrange__Protocol__Signer__BaseUrl=${TONG_SIGN_URL:?Set TONG_SIGN_URL first}" \
  -e "Lagrange__Protocol__Signer__Token=${TONG_ACCESS_TOKEN:?Set TONG_ACCESS_TOKEN first}" \
  -e "Milky__AccessToken=${MILKY_ACCESS_TOKEN:?Set MILKY_ACCESS_TOKEN first}" \
  ghcr.io/tong068/lagrange.milky:latest
```

不需要克隆源码或另外创建 JSON 文件。镜像已设置 Linux 平台、完整 54395 profile、
`TongLifecycle=true`、关闭 stock 自动重连/重登，以及容器内监听 `*:3000`。
宿主机默认仅开放 `127.0.0.1:3000`；机器人在其他机器上时按需要改成 `-p 3000:3000`。
不要同时运行两个相同账号的登录实例。

## 登录和使用

```bash
docker logs -f --tail 100 lagrange-milky
```

首次启动、尚无本地票据时进行二维码登录，二维码及验证提示显示在日志中。按照本次提示扫码、确认；遇到验证码时，
在浏览器打开本次日志中的链接完成交互。按 Ctrl+C 只退出 `docker logs`，容器继续运行。
日志可能包含二维码和验证链接，不要公开完整日志。

后续启动若保存了 A1 和有效账号、NT UID，会自动走普通 EasyLogin 快捷登录。
配置账号非零时必须与缓存账号一致。签名服务每次仍创建新的 SDK 状态，执行密钥交换和 EasyLogin，
成功后初始化账号 SDK 并重新认证安全 token；不会导入旧签名 token/cache，也不会仅凭 D2 宣布在线。

账号密码登录是可选的：启动命令增加 `-e Lagrange__Login__Password`，
并先在宿主机设置同名环境变量。QQ 密码只交给 Lagrange，不配置到 Tong.sign。
本镜像不补造上游尚未实现的 Linux 短信编解码或 AccountPush 材料。

登录成功后再连接业务 API：

```bash
curl --fail-with-body http://127.0.0.1:3000/api/get_login_info \
  -H "Authorization: Bearer $MILKY_ACCESS_TOKEN" \
  -H 'Content-Type: application/json' \
  --data '{}'
```

HTTP API 地址为 `http://服务器地址:3000/api/...`，WebSocket 为 `ws://服务器地址:3000/event`，
携带 Milky 的 Bearer 令牌。`GET /` 返回 404 是正常结果：Milky 没有网页首页。
HTTP 服务在登录完成后启动；等待扫码时端口尚未就绪不代表容器启动失败。
不配置依赖 QQ 在线状态的 Docker 自动重启探针，以免扫码期间重复创建登录实例。

## 数据、重启和更新

| 路径 | 内容 |
| --- | --- |
| `/data/appsettings.json` | 首次启动从镜像复制的公共配置，之后保留；环境变量优先 |
| `/data/session/` | 当前登录的配置副本、keystore 和二维码；重启时复用本地 QQ 票据 |
| `/data/sessions/previous.XXXXXXXXXX/session/` | 显式 fresh 登录归档的历史会话 |
| `lagrange-milky-data` | 保存上述文件的 Docker 命名卷 |

默认 `LAGRANGE_LOGIN_MODE=resume`，保留当前目录并让 provider 校验本地票据。
只有 D2/A2、缺 A1，缓存账号不符，或缺 NT UID 时明确失败；EasyLogin 被拒绝或要求尚未接通的
异常设备确认时也不会自动把同一签名 flow 改成二维码或密码。

需要重新扫码时，在创建容器的命令中增加 **`-e LAGRANGE_LOGIN_MODE=fresh`**。
入口会先把当前目录整体归档，再建立新的 `/data/session`；历史票据不删除。
这个环境变量每次启动都会生效；新登录成功后，可用同一命名卷重新创建容器、去掉该变量，恢复默认快捷登录。
从早期“每次随机目录”的镜像升级时不会自动猜选历史账号；若要复用旧票据，
先由管理员核对账号和设备，把对应历史目录的配置及 `.ks` 文件放入新卷的
`/data/session`。否则重新登录一次；旧卷保持不变。

在文件中自定义配置时编辑 `/data/appsettings.json`，下一次启动会复制其当前内容；
不要把 `TongLifecycle` 关闭后继续使用 Tong.sign 地址。

镜像以 UID/GID **1654:1654** 运行。上面的命名卷自动获得所需目录所有权；
使用宿主机目录挂载时，提前创建目录并赋予 1654 写权限。

普通停止：

```bash
docker stop --time 30 lagrange-milky
```

更新：

```bash
docker pull ghcr.io/tong068/lagrange.milky:latest
docker stop --time 30 lagrange-milky
docker rm lagrange-milky
# 保留原来的环境变量和命名卷，重新执行上面的 docker run。
```

配置变化也需要重新创建容器。`docker restart` 不会更新创建容器时的环境变量。
不要用 `docker volume rm lagrange-milky-data` 做日常升级。
Tong.sign 服务若也重启了，应一起结束旧 Milky 实例，再建立新的登录上下文。

## 与 Tong.sign 放在同一 Docker 网络

如果两个容器加入同一个用户创建的 Docker 网络，且签名容器名为 `tong-sign`，
将 `TONG_SIGN_URL` 设置为 `http://tong-sign:18080/api/`，并在 Milky 命令中增加
`--network 该网络名`。两个容器必须都连接这个网络。
容器中的 `127.0.0.1` 指向容器自身，不能用它访问另一个容器。
跨服务器部署可以继续使用你的 HTTPS 签名地址。

## CI、标签和自行构建

推送 `master` 后，[Tong Milky checks and GHCR](https://github.com/Tong068/Lagrange.Core/actions/workflows/milky-docker.yaml)
先构建与运行 Core/适配检查，再构建镜像，在无外网的容器中检查镜像自带 DLL 和真实启动入口，
全部通过后才发布同一个已测试镜像。发布使用仓库自动提供的 `GITHUB_TOKEN`，无需设置生产令牌 secret。

- `ghcr.io/tong068/lagrange.milky:latest`：master 最新通过检查的构建。
- `ghcr.io/tong068/lagrange.milky:master`：同一构建的分支标签。
- `ghcr.io/tong068/lagrange.milky:sha-<完整提交>`：固定版本。
- 推送 `milky-v*` Git 标签会额外发布同名镜像标签；PR 仅验证，不发布。

```bash
git clone https://github.com/Tong068/Lagrange.Core.git
cd Lagrange.Core
docker build --build-arg SOURCE_REVISION="$(git rev-parse HEAD)" \
  -f Lagrange.Milky/Resources/Dockerfile -t tong-milky:local .
```

本地源码构建不需要 Tong.sign 源码、私有仓库 token 或运行中的 QQ。
`.dockerignore` 排除 `.private`、编译目录、环境文件和运行票据。
镜像完成离线构建与容器启动测试不等于已完成真实 QQ 登录或长时间在线验证，见 [验证范围](validation.md)。
