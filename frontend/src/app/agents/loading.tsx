import { Card } from "@/components/ui/Card";
import { PageHeader } from "@/components/ui/PageHeader";
import { TableSkeleton } from "@/components/ui/Skeleton";

export default function AgentsLoading() {
  return (
    <div className="flex flex-col gap-8">
      <PageHeader
        title="Site agents"
        description="The service installed at each site that reads its devices on the local network and uploads to this server."
      />
      <Card>
        <TableSkeleton columns={8} rows={3} />
      </Card>
    </div>
  );
}
