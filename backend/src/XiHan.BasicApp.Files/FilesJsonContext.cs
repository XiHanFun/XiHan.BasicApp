// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Text.Json.Serialization;
using XiHan.BasicApp.Contracts.Batch;
using XiHan.BasicApp.Contracts.Paging;
using XiHan.BasicApp.Contracts.Realtime;
using XiHan.BasicApp.Files.Operations.ExportTasks;
using XiHan.BasicApp.Files.Operations.Files;
using XiHan.BasicApp.Files.Operations.ImportHistories;
using XiHan.BasicApp.Files.Operations.ImportTasks;
using XiHan.BasicApp.Files.Operations.StorageConfigs;

namespace XiHan.BasicApp.Files;

/// <summary>
/// 文件包操作与上传端点的请求 / 响应序列化上下文
/// </summary>
/// <remarks>
/// 源生成；枚举按字符串
/// </remarks>
[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    PropertyNameCaseInsensitive = true,
    NumberHandling = JsonNumberHandling.AllowReadingFromString,
    UseStringEnumConverter = true)]
[JsonSerializable(typeof(PageRequest))]
[JsonSerializable(typeof(BatchResult))]
[JsonSerializable(typeof(FileResponse))]
[JsonSerializable(typeof(PageResult<FileResponse>))]
[JsonSerializable(typeof(GetFileRequest))]
[JsonSerializable(typeof(UpdateFileRequest))]
[JsonSerializable(typeof(SetFileStatusRequest))]
[JsonSerializable(typeof(FileIdsRequest))]
[JsonSerializable(typeof(PresignFileRequest))]
[JsonSerializable(typeof(PresignFileResponse))]
[JsonSerializable(typeof(FastUploadFileRequest))]
[JsonSerializable(typeof(FastUploadFileResponse))]
[JsonSerializable(typeof(FileStoragesResponse))]
[JsonSerializable(typeof(FileStorageResponse))]
[JsonSerializable(typeof(CopyFileStorageRequest))]
[JsonSerializable(typeof(FileStorageRequest))]
[JsonSerializable(typeof(SetFileStorageStatusRequest))]
[JsonSerializable(typeof(StorageConfigResponse))]
[JsonSerializable(typeof(PageResult<StorageConfigResponse>))]
[JsonSerializable(typeof(StorageConfigIdRequest))]
[JsonSerializable(typeof(CreateStorageConfigRequest))]
[JsonSerializable(typeof(UpdateStorageConfigRequest))]
[JsonSerializable(typeof(SetStorageConfigStatusRequest))]
[JsonSerializable(typeof(StorageConfigIdsRequest))]
[JsonSerializable(typeof(SubmitExportTaskRequest))]
[JsonSerializable(typeof(ExportTaskResponse))]
[JsonSerializable(typeof(PageResult<ExportTaskResponse>))]
[JsonSerializable(typeof(ExportTaskIdRequest))]
[JsonSerializable(typeof(ExportTaskIdsRequest))]
[JsonSerializable(typeof(TaskProgressPayload))]
[JsonSerializable(typeof(List<ExportColumnSnapshot>))]
[JsonSerializable(typeof(SubmitImportTaskRequest))]
[JsonSerializable(typeof(ImportTaskIdRequest))]
[JsonSerializable(typeof(ImportTaskResponse))]
[JsonSerializable(typeof(List<ImportRowError>))]
[JsonSerializable(typeof(CreateImportHistoryRequest))]
[JsonSerializable(typeof(ImportHistoryResponse))]
[JsonSerializable(typeof(RecentImportHistoriesRequest))]
[JsonSerializable(typeof(ImportHistoriesResponse))]
[JsonSerializable(typeof(StartUploadRequest))]
[JsonSerializable(typeof(UploadSessionRequest))]
[JsonSerializable(typeof(SignUploadPartsRequest))]
[JsonSerializable(typeof(FileUploadResponse))]
[JsonSerializable(typeof(SignUploadPartsResponse))]
[JsonSerializable(typeof(FileUploadPolicyRequest))]
[JsonSerializable(typeof(FileUploadPolicyResponse))]
public sealed partial class FilesJsonContext : JsonSerializerContext;
