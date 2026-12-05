import { Avatar } from "@/components/ui/Avatar";
import { Card } from "@/components/ui/Card";
import { PageHeader } from "@/components/ui/PageHeader";
import { StatusPill } from "@/components/ui/StatusPill";
import { type AppUser, getCurrentUser, getUsers } from "@/lib/api";
import { formatRelativeTime } from "@/lib/relative-time";
import { AddUserButton } from "./AddUserButton";
import { EditUserButton } from "./EditUserButton";
import { ResetPasswordButton } from "./ResetPasswordButton";

export const dynamic = "force-dynamic";

function UserStatus({ user }: { user: AppUser }) {
  if (!user.isActive) return <StatusPill tone="neutral">Deactivated</StatusPill>;
  if (user.isLocked) return <StatusPill tone="danger">Locked</StatusPill>;
  return <StatusPill tone="success">Active</StatusPill>;
}

export default async function UsersPage() {
  const [users, me] = await Promise.all([getUsers(), getCurrentUser()]);

  return (
    <div className="flex flex-col gap-8">
      <PageHeader
        title="IT users"
        description="Everyone who can sign in to this app. All IT users can manage devices, attendance and each other."
        action={<AddUserButton />}
      />

      <Card>
        <div className="overflow-x-auto">
          <table className="w-full border-collapse text-sm">
            <thead>
              <tr className="border-b border-border-strong text-left text-xs font-medium tracking-wide text-muted uppercase">
                <th className="px-4 py-3">Name</th>
                <th className="px-4 py-3">Status</th>
                <th className="px-4 py-3">Last sign-in</th>
                <th className="px-4 py-3">
                  <span className="sr-only">Actions</span>
                </th>
              </tr>
            </thead>
            <tbody>
              {users.map((user) => {
                const isSelf = user.id === me.id;
                return (
                  <tr key={user.id} className="border-b border-border last:border-0 hover:bg-background">
                    <td className="px-4 py-3">
                      <div className="flex items-center gap-3">
                        <Avatar label={user.displayName} />
                        <div>
                          <p className="font-medium text-foreground">
                            {user.displayName}
                            {isSelf && <span className="ml-2 text-xs font-normal text-muted">(you)</span>}
                          </p>
                          <p className="font-mono text-xs text-muted">{user.userName}</p>
                        </div>
                      </div>
                    </td>
                    <td className="px-4 py-3">
                      <UserStatus user={user} />
                    </td>
                    <td className="px-4 py-3 text-muted" title={user.lastLoginAt ?? undefined}>
                      {formatRelativeTime(user.lastLoginAt)}
                    </td>
                    <td className="px-4 py-3">
                      <div className="flex items-center justify-end gap-2">
                        {!isSelf && user.isActive && <ResetPasswordButton user={user} />}
                        <EditUserButton user={user} isSelf={isSelf} />
                      </div>
                    </td>
                  </tr>
                );
              })}
            </tbody>
          </table>
        </div>
      </Card>
    </div>
  );
}
