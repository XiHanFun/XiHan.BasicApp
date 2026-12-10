// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Text.Json.Serialization;
using XiHan.BasicApp.Contracts.Batch;
using XiHan.BasicApp.Contracts.Paging;
using XiHan.BasicApp.Identity.Domain.Services;
using XiHan.BasicApp.Identity.Operations.Auth;
using XiHan.BasicApp.Identity.Operations.Impersonation;
using XiHan.BasicApp.Identity.Operations.ApiCredentials;
using XiHan.BasicApp.Identity.Operations.ExternalParties;
using XiHan.BasicApp.Identity.Operations.MyApiCredentials;
using XiHan.BasicApp.Identity.Operations.MyPasskeys;
using XiHan.BasicApp.Identity.Operations.MyTrustedDevices;
using XiHan.BasicApp.Identity.Infrastructure;
using XiHan.BasicApp.Identity.Operations.Profile;
using XiHan.BasicApp.Identity.Operations.Sessions;
using XiHan.BasicApp.Identity.Operations.UserSettings;
using XiHan.BasicApp.Identity.Operations.Users;

namespace XiHan.BasicApp.Identity;

/// <summary>
/// 本包全部请求 / 响应 DTO 的源生成序列化上下文
/// </summary>
/// <remarks>
/// 操作登记、HTTP 载荷绑定与响应编码都用它，不走反射
/// camelCase 属性名、不区分大小写、允许从字符串读数字（路由值与查询串都是字符串）、枚举写成字符串（前端得到字面量联合类型）
/// </remarks>
[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    PropertyNameCaseInsensitive = true,
    NumberHandling = JsonNumberHandling.AllowReadingFromString,
    UseStringEnumConverter = true)]
[JsonSerializable(typeof(CreateUserRequest))]
[JsonSerializable(typeof(ImportUsersRequest))]
[JsonSerializable(typeof(ImportUsersResponse))]
[JsonSerializable(typeof(GetUserRequest))]
[JsonSerializable(typeof(UpdateUserRequest))]
[JsonSerializable(typeof(UserIdsRequest))]
[JsonSerializable(typeof(ResetPasswordRequest))]
[JsonSerializable(typeof(SetUserLoginPolicyRequest))]
[JsonSerializable(typeof(UserLoginPolicyResponse))]
[JsonSerializable(typeof(CloseAccountRequest))]
[JsonSerializable(typeof(AccountClosedResponse))]
[JsonSerializable(typeof(PageRequest))]
[JsonSerializable(typeof(UserResponse))]
[JsonSerializable(typeof(UserListItemResponse))]
[JsonSerializable(typeof(PageResult<UserListItemResponse>))]
[JsonSerializable(typeof(UserDetailRequest))]
[JsonSerializable(typeof(UserDetailResponse))]
[JsonSerializable(typeof(BatchResult))]
[JsonSerializable(typeof(PasswordChangedResponse))]
[JsonSerializable(typeof(LoginRequest))]
[JsonSerializable(typeof(RefreshRequest))]
[JsonSerializable(typeof(LogoutRequest))]
[JsonSerializable(typeof(LogoutResponse))]
[JsonSerializable(typeof(LockRequest))]
[JsonSerializable(typeof(LockResponse))]
[JsonSerializable(typeof(UnlockRequest))]
[JsonSerializable(typeof(UnlockResponse))]
[JsonSerializable(typeof(StepUpMethodsRequest))]
[JsonSerializable(typeof(StepUpMethodsResponse))]
[JsonSerializable(typeof(SendStepUpCodeRequest))]
[JsonSerializable(typeof(StepUpRequest))]
[JsonSerializable(typeof(MeRequest))]
[JsonSerializable(typeof(MeResponse))]
[JsonSerializable(typeof(TokenResponse))]
[JsonSerializable(typeof(ChangePasswordRequest))]
[JsonSerializable(typeof(GetUserSettingRequest))]
[JsonSerializable(typeof(UpdateUserSettingRequest))]
[JsonSerializable(typeof(UserSettingResponse))]
[JsonSerializable(typeof(OnlineSessionResponse))]
[JsonSerializable(typeof(PageResult<OnlineSessionResponse>))]
[JsonSerializable(typeof(ApiCredentialAdminResponse))]
[JsonSerializable(typeof(ExternalPartyResponse))]
[JsonSerializable(typeof(PageResult<ExternalPartyResponse>))]
[JsonSerializable(typeof(ExternalPartyDetailResponse))]
[JsonSerializable(typeof(ExternalCategoriesResponse))]
[JsonSerializable(typeof(ListExternalCategoriesRequest))]
[JsonSerializable(typeof(GetExternalPartyRequest))]
[JsonSerializable(typeof(CreateExternalPartyRequest))]
[JsonSerializable(typeof(UpdateExternalPartyRequest))]
[JsonSerializable(typeof(SetExternalPartyStatusRequest))]
[JsonSerializable(typeof(DeleteExternalPartiesRequest))]
[JsonSerializable(typeof(ExternalPartyAccountsRequest))]
[JsonSerializable(typeof(SetExternalPartyMasterRequest))]
[JsonSerializable(typeof(PageResult<ApiCredentialAdminResponse>))]
[JsonSerializable(typeof(SetApiCredentialRateLimitRequest))]
[JsonSerializable(typeof(SetApiCredentialStatusRequest))]
[JsonSerializable(typeof(SessionSummaryRequest))]
[JsonSerializable(typeof(SessionSummaryResponse))]
[JsonSerializable(typeof(RevokeSessionsRequest))]
[JsonSerializable(typeof(ForceLogoutPayload))]
[JsonSerializable(typeof(UserSettingChangedPayload))]
[JsonSerializable(typeof(SwitchTenantRequest))]
[JsonSerializable(typeof(ActivateRolesRequest))]
[JsonSerializable(typeof(ImpersonationSettings))]
[JsonSerializable(typeof(PasswordSettings))]
[JsonSerializable(typeof(TwoFactorPolicy))]
[JsonSerializable(typeof(SecurityAlertSettings))]
[JsonSerializable(typeof(List<string>))]
[JsonSerializable(typeof(StartImpersonationRequest))]
[JsonSerializable(typeof(StopImpersonationRequest))]
[JsonSerializable(typeof(ImpersonationCandidatesRequest))]
[JsonSerializable(typeof(ImpersonationCandidateResponse))]
[JsonSerializable(typeof(PageResult<ImpersonationCandidateResponse>))]
[JsonSerializable(typeof(LoginResponse))]
[JsonSerializable(typeof(VerifyTwoFactorRequest))]
[JsonSerializable(typeof(CaptchaRequest))]
[JsonSerializable(typeof(CaptchaResponse))]
[JsonSerializable(typeof(LoginConfigRequest))]
[JsonSerializable(typeof(LoginConfigResponse))]
[JsonSerializable(typeof(PasswordPolicyResponse))]
[JsonSerializable(typeof(ProfileRequest))]
[JsonSerializable(typeof(ProfileResponse))]
[JsonSerializable(typeof(SendVerificationCodeRequest))]
[JsonSerializable(typeof(ContactCodeRequest))]
[JsonSerializable(typeof(SendChangeContactCodeRequest))]
[JsonSerializable(typeof(CodeSentResponse))]
[JsonSerializable(typeof(SendLoginCodeRequest))]
[JsonSerializable(typeof(LoginByCodeRequest))]
[JsonSerializable(typeof(BeginPasskeyLoginRequest))]
[JsonSerializable(typeof(BeginPasskeyLoginResponse))]
[JsonSerializable(typeof(LoginByPasskeyRequest))]
[JsonSerializable(typeof(RegisterRequest))]
[JsonSerializable(typeof(RegisterResponse))]
[JsonSerializable(typeof(RequestPasswordResetRequest))]
[JsonSerializable(typeof(ResetPasswordWithCodeRequest))]
[JsonSerializable(typeof(PasswordResetResponse))]
[JsonSerializable(typeof(SendTwoFactorCodeRequest))]
[JsonSerializable(typeof(TotpSetupResponse))]
[JsonSerializable(typeof(RecoveryCodesResponse))]
[JsonSerializable(typeof(TwoFactorChangeRequest))]
[JsonSerializable(typeof(TwoFactorMethodRequest))]
[JsonSerializable(typeof(ExternalLoginRequest))]
[JsonSerializable(typeof(ExternalLoginResponse))]
[JsonSerializable(typeof(ExternalLoginsResponse))]
[JsonSerializable(typeof(BeginExternalBindRequest))]
[JsonSerializable(typeof(BeginExternalBindResponse))]
[JsonSerializable(typeof(LinkExternalLoginRequest))]
[JsonSerializable(typeof(MySessionResponse))]
[JsonSerializable(typeof(MySessionsResponse))]
[JsonSerializable(typeof(RevokeMySessionRequest))]
[JsonSerializable(typeof(NotificationPreferenceResponse))]
[JsonSerializable(typeof(UpdateNotificationPreferenceRequest))]
[JsonSerializable(typeof(UpdateProfileRequest))]
[JsonSerializable(typeof(ChangeUserNameRequest))]
[JsonSerializable(typeof(UnlinkExternalLoginRequest))]
[JsonSerializable(typeof(MyPasskeysRequest))]
[JsonSerializable(typeof(MyPasskeyResponse))]
[JsonSerializable(typeof(MyPasskeysResponse))]
[JsonSerializable(typeof(BeginCreateMyPasskeyRequest))]
[JsonSerializable(typeof(BeginCreateMyPasskeyResponse))]
[JsonSerializable(typeof(CreateMyPasskeyRequest))]
[JsonSerializable(typeof(UpdateMyPasskeyRequest))]
[JsonSerializable(typeof(MyPasskeyIdsRequest))]
[JsonSerializable(typeof(MyTrustedDevicesRequest))]
[JsonSerializable(typeof(MyTrustedDeviceResponse))]
[JsonSerializable(typeof(MyTrustedDevicesResponse))]
[JsonSerializable(typeof(MyTrustedDeviceIdsRequest))]
[JsonSerializable(typeof(SecureAccountResponse))]
[JsonSerializable(typeof(MyApiCredentialsRequest))]
[JsonSerializable(typeof(MyApiCredentialResponse))]
[JsonSerializable(typeof(MyApiCredentialsResponse))]
[JsonSerializable(typeof(CreateMyApiCredentialRequest))]
[JsonSerializable(typeof(MyApiCredentialIdRequest))]
[JsonSerializable(typeof(MyApiCredentialIdsRequest))]
[JsonSerializable(typeof(UpdateMyApiCredentialRequest))]
[JsonSerializable(typeof(ApiCredentialSecretResponse))]
[JsonSerializable(typeof(MyApiSettingsResponse))]
[JsonSerializable(typeof(UpdateMyApiSettingsRequest))]
public sealed partial class IdentityJsonContext : JsonSerializerContext;
