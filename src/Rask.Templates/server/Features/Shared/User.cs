namespace Company.RaskServer.Features.Shared;

// Your user. Add the columns your app needs — a locale, a team id — and create the migration with
// `rask db add AddUserColumns`; the app applies it when it starts.
//
// It says IUser, so the build generates everything a sign-in needs into it — the email, the password hash, the
// confirmation and the roles — which is why it is partial. It is an aggregate like any other, so read it with
// User.Where(u => u.Id == id) and change it with User.Update(id, u => u.Rename(name)); register, sign in and reset
// passwords on it too — User.Register, User.SignIn, User.ResetPassword — the only way the credentials change.
//
// It is keyed by a UserId, as User.Current?.Id reads it; Rask stores and carries it as the Guid it holds. Nothing
// declares UserId: an aggregate's id is generated (a version-7 Guid), and another table that names a user keeps a
// UserId, never a bare Guid.
public sealed partial class User : Aggregate<UserId>, IUser
{
    // None until the person gives one: an account an administrator invites is made without it.
    public UserDisplayName? DisplayName { get; private set; }

    public void Rename(string displayName) => DisplayName = UserDisplayName.CreateOptional(displayName, nameof(DisplayName));
}

// The name a user is shown by. Its rules are checked wherever one is made — the register form asks the same.
public sealed partial record UserDisplayName(string Value) : Text(Value, MaxLength: MaxLength, Required: false)
{
    public const int MaxLength = 100;
}
