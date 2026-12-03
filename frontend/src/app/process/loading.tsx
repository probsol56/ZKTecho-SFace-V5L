import { Card } from "@/components/ui/Card";
import { PageHeader } from "@/components/ui/PageHeader";
import { Skeleton, TableSkeleton } from "@/components/ui/Skeleton";

export default function ProcessLoading() {
  return (
    <div className="flex flex-col gap-8">
      <PageHeader
        title="Process attendance"
        description="Re-download a date range from the devices and recalculate attendance in one step. Today is processed automatically - use this for past days."
      />
      <Card className="flex flex-col gap-4 p-6">
        <div className="flex gap-4">
          <Skeleton className="h-9 w-40" />
          <Skeleton className="h-9 w-40" />
        </div>
        <Skeleton className="h-4 w-64" />
        <Skeleton className="h-9 w-40" />
      </Card>
      <Card>
        <TableSkeleton columns={4} rows={3} />
      </Card>
    </div>
  );
}
