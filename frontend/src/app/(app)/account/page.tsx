import { Card } from "@/components/ui/Card";
import { PageHeader } from "@/components/ui/PageHeader";
import { getCurrentUser } from "@/lib/api";
import { ChangePasswordForm } from "./ChangePasswordForm";

export const dynamic = "force-dynamic";

export default async function AccountPage() {
  const me = await getCurrentUser();

  return (
    <div className="flex flex-col gap-8">
      <PageHeader
        title="Your account"
        description={
          <>
            Signed in as <span className="font-medium text-foreground">{me.displayName}</span> (
            <span className="font-mono">{me.userName}</span>).
          </>
        }
      />
      <Card>
        <div className="p-6">
          <h2 className="mb-4 text-base font-semibold text-foreground">Change password</h2>
          <ChangePasswordForm />
        </div>
      </Card>
    </div>
  );
}
