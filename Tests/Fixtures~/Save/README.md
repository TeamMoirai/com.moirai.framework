# 存档回归语料

入库的历史存档样本：回归用例只读加载，任何一项变红都说明线格式或读路径发生了未声明的变化。

| 目录 | 采集基线 |
|---|---|
| `v1/` | M0 基线（2026-12-05），早于异步关闭与迁移历史改版 |

| 样本 | 预期 |
|---|---|
| `plain_json.sav` | 明文 JSON，数据块按原值读回 |
| `aes_gzip_json.sav` | AES 加密 + GZip 压缩，数据块按原值读回 |
| `aes_json_history.sav` | 加密档含旧格式（三段式）迁移历史，原样读回 |
| `truncated_header.sav` | 不足一个文件头，判 `InvalidFormat` |
| `block_bitflip.sav` | 单块位翻转且头 CRC 已重算：健康块可读，坏块判 `Corrupted` |
| `unknown_backend_id.sav` | 块后端不在册，判 `InvalidFormat` |
| `unknown_compression_id.sav` | 压缩提供方 ID 未知，判 `UnsupportedVersion` |

## 约定

- 语料只读。缺失或读不回时不要重建，先查线格式是否变化。
- 线格式有意变更时另起版本目录，旧目录原样保留。
- 加密样本的口令是语料专用占位值，不是任何项目的密钥。

## 重建

重建等于改写历史样本，只在有意识换代语料时手动执行：

```
unity command test run --mode editor --filter SaveCorpusGeneratorTests --include-explicit
```

重建后跑 `SaveCorpusRegressionTests` 确认预期。
