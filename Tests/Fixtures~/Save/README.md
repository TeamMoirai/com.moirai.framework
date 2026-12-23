# 存档回归语料

入库的存档样本：回归用例只读加载，任何一项变红都说明线格式或读路径发生了未声明的变化。

| 目录 | 采集基线 |
|---|---|
| `baseline/` | 当前写出管线（2026-12-23 换代重建：弃用历史格式兼容后按现行管线生成的单一基线） |

| 样本 | 预期 |
|---|---|
| `plain_json.sav` | 明文 JSON，数据块按原值读回 |
| `aes_gzip_json.sav` | AES 加密 + GZip 压缩，数据块按原值读回 |
| `aes_json_history.sav` | 加密档含迁移历史（四段式，迁移器以稳定 ID 入史），原样读回 |
| `truncated_header.sav` | 不足一个文件头，判 `InvalidFormat` |
| `block_bitflip.sav` | 单块位翻转且头 CRC 已重算：健康块可读，坏块判 `Corrupted` |
| `unknown_backend_id.sav` | 块后端不在册，判 `InvalidFormat` |
| `unknown_compression_id.sav` | 压缩提供方 ID 未知，判 `UnsupportedVersion` |

## 约定

- 语料只读。缺失或读不回时不要重建，先查线格式是否变化。
- 线格式有意变更时另起目录归档旧基线，新基线按现行管线重建。
- 加密样本的口令是语料专用占位值，不是任何项目的密钥。

## 重建

重建等于改写基线样本，只在有意识换代语料时手动执行：

```
unity command test run --mode editor --filter SaveCorpusGeneratorTests --include-explicit
```

重建后跑 `SaveCorpusRegressionTests` 确认预期。
