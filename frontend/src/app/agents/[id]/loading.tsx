import { Card } from "@/components/ui/Card";
import { TableSkeleton } from "@/components/ui/Skeleton";

export default function AgentDetailLoading() {
  return (
    <div className="flex flex-col gap-8">
      <Card>
        <TableSkeleton columns={5} rows={1} />
      </Card>
      <Card>
        <TableSkeleton columns={6} rows={3} />
      </Card>
      <Card>
        <TableSkeleton columns={6} rows={4} />
      </Card>
    </div>
  );
}
