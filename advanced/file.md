来源：https://basicapp.docs.xihanfun.com/advanced/file

# 文件上传与存储

给单据加附件、上传图片、下载文件，都用现成的上传组件，业务表里只存一个文件 ID。大文件自动分片、断了能接着传；存到本地磁盘还是对象存储，在页面上切换，代码不动。

## 给单据加一个附件

实体加一列存文件 ID：

```csharp
/// <summary>
/// 合同扫描件
/// </summary>
[SugarColumn(ColumnName = "scan_file_id", IsNullable = true, ColumnDescription = "合同扫描件")]
public Guid? ScanFileId { get; set; }
```

表单里放 `XFileRefUpload`，它负责上传、显示文件名和打开，字段值就是文件 ID。图片写 `kind="image"`，会显示预览图：

```vue
<XhFieldRoot>
  <XhFieldLabel>{{ t('mypackage.contracts.fields.scan_file') }}</XhFieldLabel>
  <XFileRefUpload v-model:value="form.scanFileId" kind="file" />
</XhFieldRoot>
```

传完保存，在「平台管理 › 文件服务 › 文件管理」里能看到这个文件。使用的人要有上传权限 `files.files.create` 和查看权限 `files.files.read`。

传不上去时看错误码：

| 状态码与错误码 | 原因 |
| --- | --- |
| 403 `SECURITY_DENIED_004` | 这个账号没有上传权限 |
| 400 `FILES_VALIDATION_026` | 扩展名不在允许的类型里，见下面「放行更多文件类型」 |
| 400 `FILES_VALIDATION_027` | 内容和扩展名对不上，多半是直接改过文件名 |
| 400 `FILES_VALIDATION_005` | 超过大小上限 |
| 413，没有错误码 | 被前面的 Nginx 挡了，见 [Nginx 与 HTTPS](/engineering/nginx) |
| 503 `FILES_UNAVAILABLE_001` | 没有设默认的存储配置 |

::: warning 只存 ID，不要存地址
下载地址是带签名的，缺省 30 分钟后失效。需要展示时再用文件 ID 换一个新的。
:::

## 自己写上传按钮

调 `uploadFile`，进度和取消都能接：

```ts
import { uploadFile } from '~/files'

const file = await uploadFile(picked, {
  onProgress: percent => progress.value = percent,
  signal: controller.signal,
})
form.scanFileId = file.id
```

下载时换一个签名地址：

```ts
import { files } from '~/contracts'
import { endpointUrl } from '~/request'

const { url } = await files.presign({ id: form.scanFileId, download: true })
window.location.assign(endpointUrl(url)) // 带附件响应头，浏览器直接下载，页面不会跳走
```

## 秒传与断点续传怎么工作

<PlatformFileUploadDiagram />

- **秒传**：上传前先算内容摘要，同一个租户里已经有相同内容就直接得到一条新的文件记录，存储里只留一份。200 MB 以内的文件会尝试；摘要要在 HTTPS 或 localhost 下才能算，其他环境直接上传。
- **分片**：超过 16 MB 的文件切成 8 MB 一片，3 片同时传。用对象存储时直接传到存储，不经过后端。
- **续传**：断网或刷新页面后再选同一个文件，只补没传完的片。`XFileRefUpload` 会显示「继续上传」；自己调 `uploadFile` 时，收到 `ResumableUploadError` 就让用户重试。一次上传最长保留 24 小时。

传完后端会重新核对大小和内容，对不上就算失败。

## 只让能看单据的人看附件

文件库的权限是整体的：有查看权限就能看所有文件。想让附件跟着单据的权限走，用 `IAttachmentFiles`，文件记上你的来源名，谁能传、谁能看由你判断。

先在 `XiHan.BasicApp.Host/Endpoints` 写一个上传端点，权限用你自己的：

```csharp [Endpoints/ContractEndpoints.cs]
internal static class ContractEndpoints
{
    public static IEndpointRouteBuilder MapContractEndpoints(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapPost("/api/contracts/attachments", UploadAsync)
            .RequireXiHanPermission(MyPackagePermissions.ContractsCreate)
            .DisableAntiforgery()
            .Accepts<IFormFile>("multipart/form-data")
            .AddEndpointFilter(new AuditedEndpointFilter("contracts.upload", audited: true));
        return endpoints;
    }

    private static async Task<IResult> UploadAsync(HttpContext http, IAttachmentFiles attachments, FilesOptions options)
    {
        var context = FileEndpoints.ContextOf(http);
        var read = await FileEndpoints.ReadFormFileAsync(http, options).ConfigureAwait(false);
        if (!read.TryGetValue(out var upload))
        {
            return FileEndpoints.Fail(context, read.Error!);
        }

        await using var content = upload.File.OpenReadStream();
        var saved = await attachments.UploadAsync(context, "contract", content, upload.File.FileName, upload.File.ContentType).ConfigureAwait(false);
        return saved.TryGetValue(out var file)
            ? Results.Json(file, MyPackageJsonContext.Default.AttachmentFile)
            : FileEndpoints.Fail(context, saved.Error!);
    }
}
```

在 `BasicAppHost` 里 `MapFileEndpoints()` 旁边调用它。前端用 `useAttachmentUpload` 配 `XAttachmentUpload` 组件，`source` 也写 `contract`。

之后在操作里：

- **保存单据**：用 `FindAsync` 取回文件，核对 `Source` 是 `contract`、`UploadedBy` 是当前用户，再记下 ID。
- **下载**：先判断能不能看这张单据，再用 `SignAsync` 换地址返回给前端。
- **删除单据**：用 `DeleteAsync` 一并删掉附件，它只删来源相同的文件。

聊天附件就是这么做的，照着 `ChatEndpoints` 和 `ChatMessageService` 写。

## 存一份用完就删的文件

生成的压缩包、报表这类只留几天的文件，用 `ITemporaryFiles`：

```csharp
var saved = await temporaryFiles.SaveAsync(context, "mypackage", stream, "对账单.zip", "application/zip", TimeSpan.FromDays(7)).ConfigureAwait(false);
```

到期就读不到，内容由每小时一次的作业清掉。

## 放行更多文件类型

缺省只收图片、办公文档、压缩包和常见音视频，扩展名和文件内容都会核对。改白名单时要写全，它会替换缺省的：

```json
"BasicApp": {
  "Files": {
    "MaxUploadBytes": 209715200,
    "Upload": {
      "AllowedExtensions": [".pdf", ".docx", ".xlsx", ".png", ".jpg", ".dwg"],
      "AttachmentExtensions": { "contract": [".pdf"] }
    }
  }
}
```

`MaxUploadBytes` 是单个文件的上限，缺省 100 MB；`AttachmentExtensions` 给某个来源单独设。可执行文件、脚本、HTML 和 SVG 不能放行，写进去会启动失败。

## 换成对象存储

开箱存在本地目录 `App_Data/files`。打开「平台管理 › 文件服务 › 存储配置」，新增一条（AWS S3、阿里云 OSS、腾讯云 COS、MinIO 都行），填好端点、存储桶和密钥，再点「设为默认」。新上传的文件从此存到新的存储，旧文件仍在原处，照常能下载。

- 大文件由浏览器直传存储，存储桶要允许前端域名跨域 `PUT`。
- 内网的 MinIO 要在 `XiHan:Security:Outbound` 里放行，否则后端连不上。
- 租户可以加自己的存储配置；没有设默认时，用平台的默认配置。
- 部署多个实例时不要各用各的本地目录，否则读不到别的实例存的文件，改用对象存储或共享目录。

## 相关

- [导入与导出](/advanced/import-export)：把列表导成表格、批量导入
- [编辑表单](/basics/form)：把上传组件放进弹窗
