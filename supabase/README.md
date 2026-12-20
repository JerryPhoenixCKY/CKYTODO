# CKYTODO 云端部署 / Cloud deployment

**当前安装包只启用本机账号和离线空间。** 本目录提供可选云端的数据库迁移。没有配置服务时，两端均不会尝试访问 Supabase。以下步骤面向维护者，普通用户无需提供密钥。

1. 在隔离的测试项目执行 [数据库迁移](migrations/202612200001_accounts.sql)。测试用的 `tests/accounts/fixture.sql` 只能在空白、可丢弃的 PostgreSQL 中执行。它创建模拟身份环境，请勿导入线上项目。
2. 在 Supabase Auth 的 [Redirect URLs](https://supabase.com/docs/guides/auth/redirect-urls) 加入 `http://127.0.0.1:*/ckytodo/*`，供桌面程序接收浏览器的一次性授权码。应用每次选择临时本机端口和随机路径，再通过 [PKCE](https://supabase.com/docs/guides/auth/sessions/pkce-flow) 换取会话。不要放宽到外部主机。
3. 在对应平台登记应用，回调地址使用 Supabase 后台显示的 HTTPS 回调。将密钥保存在服务商控制台。只启用已通过审核并验证过的入口。
4. 修改 [assets/accounts.json](../assets/accounts.json)，填入项目 HTTPS 根地址、`sb_publishable_` 开头的公开密钥和已启用的标识。只要发布新构建即可应用配置。不要把管理密钥、OAuth 客户端密钥、短信凭据、用户会话或 `service_role` 放在安装包或 GitHub 中。
5. 先用两个独立账号和两台测试设备验证登录、拒绝授权、注销、离线编辑、重新登录、跨设备读取及冲突处理。检查短信的费用与限额。将两个账号的身份及数据分开，禁止按显示名合并。通过验证后再提供给真实用户。

| 标识 / ID | 服务端配置 / Provider configuration |
| --- | --- |
| `google` | [Google OAuth](https://supabase.com/docs/guides/auth/social-login/auth-google) |
| `apple` | [Sign in with Apple](https://supabase.com/docs/guides/auth/social-login/auth-apple) |
| `facebook` | [Facebook Login](https://supabase.com/docs/guides/auth/social-login/auth-facebook) |
| `custom:wechat` | 通过能提供微信扫码登录的身份服务建立 [自定义 OIDC 提供商](https://supabase.com/docs/guides/auth/custom-oauth-providers)。配置稳定的用户标识和有效的身份声明，并验证微信扫码完成后的重定向。仅填微信 AppID 无法登录。 |
| `phone` | [启用手机号验证和短信服务](https://supabase.com/docs/guides/auth/phone-login)，在服务端设置限流与费用控制。 |

## English

The distributed build enables local accounts and a shared offline workspace. Cloud login stays off until the maintainer configures a service and rebuilds the two clients.

1. Apply the migration above to an isolated staging project. Never run the test fixture in Supabase. It simulates Auth in an empty disposable PostgreSQL database.
2. Allow `http://127.0.0.1:*/ckytodo/*` for the desktop return URL. The desktop uses the system browser, PKCE, an ephemeral loopback port and a random path. Each identity provider redirects to the HTTPS callback shown by Supabase.
3. Configure the desired providers in the table. WeChat requires an OIDC broker that supports WeChat QR sign-in under the exact ID `custom:wechat`. Verify stable subject and identity claims. SMS needs a messaging provider, rate limits and spending controls.
4. Set `url`, `publishableKey` and `providers` in the linked JSON file and rebuild. Only a public HTTPS origin and a publishable key belong in the desktop clients. Store client secrets, admin keys and SMS credentials on the server.
5. Before rollout, test the browser return, denial and cancellation, sign-out, two independent users, two devices, failed uploads and conflicting updates. Verify both user IDs and their documents remain isolated.

## 数据范围 / Data scope

每个云端身份对应一个最大 8 MiB 的 XML 快照，包含任务、清单、回收站、日历内容和偏好。订阅地址、语音密钥、密码、字体文件和历史备份留在设备上。快照未做端到端加密。版本冲突不会自动合并，超限或未成功上传的修改留在本机。登录本机账号不会上传或自动关联云端账户。

Each cloud identity owns one XML snapshot of up to 8 MiB containing tasks, lists, Trash, calendar content and preferences. Subscription URLs, voice secrets, local passwords, installed fonts and backup files stay on the device. The snapshot has no end-to-end encryption. Writes require the last observed revision. Conflicts do not merge automatically. Oversized or unsent edits remain local. Local profiles stay separate from cloud identities.
