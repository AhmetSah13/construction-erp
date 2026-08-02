import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { useEffect, useState } from 'react';
import { useForm } from 'react-hook-form';
import { useNavigate, useParams } from 'react-router-dom';

import { toMessage } from '../api/errorMessage';
import { ApiError } from '../api/http';
import Button from '../ui/Button';
import { Card, CardBody, CardFooter, CardHeader } from '../ui/Card';
import { Input } from '../ui/Field';
import { Alert, LoadingBlock } from '../ui/Feedback';
import PageHeader from '../ui/PageHeader';
import {
  createWarehouse,
  getWarehouse,
  updateWarehouse,
  type WarehouseWriteRequest,
} from './warehousesApi';

interface WarehouseFormValues {
  code: string;
  name: string;
}

const EMPTY_FORM: WarehouseFormValues = { code: '', name: '' };

function toRequest(values: WarehouseFormValues): WarehouseWriteRequest {
  return { code: values.code.trim(), name: values.name.trim() };
}

export default function WarehouseFormPage() {
  const { id } = useParams<{ id: string }>();
  const isEdit = id !== undefined;
  const navigate = useNavigate();
  const queryClient = useQueryClient();
  const [formError, setFormError] = useState<string | null>(null);

  const existing = useQuery({
    queryKey: ['warehouse', id],
    queryFn: () => getWarehouse(id!),
    enabled: isEdit,
  });

  const {
    register,
    handleSubmit,
    reset,
    formState: { errors, isSubmitting },
  } = useForm<WarehouseFormValues>({ defaultValues: EMPTY_FORM });

  useEffect(() => {
    if (existing.data === undefined) {
      return;
    }

    reset({ code: existing.data.code, name: existing.data.name });
  }, [existing.data, reset]);

  const save = useMutation({
    mutationFn: (values: WarehouseFormValues) =>
      isEdit ? updateWarehouse(id, toRequest(values)) : createWarehouse(toRequest(values)),
    onSuccess: async (warehouse) => {
      await queryClient.invalidateQueries({ queryKey: ['warehouses'] });
      await queryClient.invalidateQueries({ queryKey: ['warehouse', warehouse.id] });
      navigate(`/inventory/warehouses/${warehouse.id}`);
    },
    onError: (error: unknown) => {
      setFormError(
        error instanceof ApiError && error.validationErrors !== null
          ? Object.values(error.validationErrors).flat().join(' ')
          : toMessage(error),
      );
    },
  });

  const busy = isSubmitting || save.isPending;

  if (isEdit && existing.isPending) {
    return <LoadingBlock label="Depo yükleniyor…" rows={5} />;
  }

  if (isEdit && existing.isError) {
    return (
      <Alert tone="danger" title="Depo yüklenemedi">
        {toMessage(existing.error)}
      </Alert>
    );
  }

  if (isEdit && existing.data?.isArchived === true) {
    return (
      <Alert tone="danger" title="Düzenleme kapalı">
        Bu depo arşivlendiği için artık düzenlenemez.
      </Alert>
    );
  }

  return (
    <section>
      <PageHeader
        title={isEdit ? 'Depoyu Düzenle' : 'Yeni Depo'}
        description={
          isEdit
            ? 'Depo bilgilerini güncelleyin. Kaydetmeden çıkmak için İptal’e basın.'
            : 'Yeni bir depo kaydı oluşturun.'
        }
      />

      <form
        noValidate
        onSubmit={(event) => {
          setFormError(null);
          void handleSubmit((values) => save.mutateAsync(values).catch(() => undefined))(event);
        }}
      >
        {formError !== null && (
          <Alert tone="danger" className="mb-4" title="Kayıt başarısız">
            {formError}
          </Alert>
        )}

        <Card className="mb-4">
          <CardHeader title="Depo Bilgileri" description="Zorunlu alanlar * ile işaretlenmiştir." />
          <CardBody className="grid gap-4 md:grid-cols-2">
            <Input
              label="Depo Kodu *"
              {...register('code', {
                required: 'Depo kodu zorunludur.',
                maxLength: { value: 50, message: 'Depo kodu en fazla 50 karakter olabilir.' },
              })}
              error={errors.code?.message}
            />

            <Input
              label="Depo Adı *"
              {...register('name', {
                required: 'Depo adı zorunludur.',
                maxLength: { value: 200, message: 'Depo adı en fazla 200 karakter olabilir.' },
              })}
              error={errors.name?.message}
            />
          </CardBody>

          <CardFooter className="flex flex-wrap items-center justify-end gap-2">
            <Button
              type="button"
              variant="outline"
              onClick={() => navigate('/inventory/warehouses')}
              disabled={busy}
            >
              İptal
            </Button>
            <Button type="submit" variant="primary" disabled={busy}>
              {busy ? 'Kaydediliyor…' : 'Kaydet'}
            </Button>
          </CardFooter>
        </Card>
      </form>
    </section>
  );
}
