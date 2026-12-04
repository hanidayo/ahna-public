using Ahna.Relay;

// 아나 서버(Docker판): 설정은 환경 변수(.env)에서 읽습니다. 서버 동작은 RelayHost.cs에 있습니다(PC 서버와 같은 코드).
static string Env(string name)=>Environment.GetEnvironmentVariable(name)??"";
var auto=Env("AHNA_UPDATE_AUTO");
var app=RelayHost.Build(new RelayOptions
{
    Args=args,
    Key=Env("AHNA_KEY"),
    Origin=Env("AHNA_ORIGIN"),
    Testing=Env("AHNA_TEST_HTTP")=="1",
    Invite=Env("AHNA_INVITE"),
    Revoked=Env("AHNA_REVOKED"),
    DataRoot=Env("AHNA_DATA") is { Length: >0 } data?data:"/data",
    AdminPassword=Env("AHNA_ADMIN_PASSWORD"),
    UpdateCheck=Env("AHNA_UPDATE_CHECK")!="off",
    UpdateSource=Env("AHNA_UPDATE_SOURCE") is { Length: >0 } source?source:null,
    UpdateAuto=auto.Length>0?auto is not ("0" or "false" or "off" or "no"):null
});
await app.RunAsync();
