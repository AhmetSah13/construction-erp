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
  createUnitOfMeasure,
  getUnitOfMeasure,
  updateUnitOfMeasure,
  type UnitOfMeasureWriteRequest,
} from './unitsOfMeasureApi';

interface UnitOfMeasureFormValues {
  code: string;
  name: string;
  quantityScale: number;
}

const EMPTY_FORM: UnitOfMeasureFormValues = { code: '', name: '', quantityScale: 6 };

function toRequest(values: UnitOfMeasureFormValues): UnitOfMeasureWriteRequest {
  return {
    code: values.code.trim(),
    name: values.name.trim(),
    quantityScale: values.quantityScale,
  };
}

export default function UnitOfMeasureFormPage() {
  const { id } = useParams<{ id: string }>();
  const isEdit = id !== undefined;
  const navigate = useNavigate();
  const queryClient = useQueryClient();
  const [formError, setFormError] = useState<string | null>(null);

  const existing = useQuery({
    queryKey: ['unit-of-measure', id],
    queryFn: () => getUnitOfMeasure(id!),
    enabled: isEdit,
  });

  const {
    register,
    handleSubmit,
    reset,
    formState: { errors, isSubmitting },
  } = useForm<UnitOfMeasureFormValues>({ defaultValues: EMPTY_FORM });

  useEffect(() => {
    if (existing.data === undefined) {
      return;
    }

    reset({
      code: existing.data.code,
      name: existing.data.name,
      quantityScale: existing.data.quantityScale,
    });
  }, [existing.data, reset]);

  const save = useMutation({
    mutationFn: (values: UnitOfMeasureFormValues) =>
      isEdit ? updateUnitOfMeasure(id, toRequest(values)) : createUnitOfMeasure(toRequest(values)),
    onSuccess: async (unit) => {
      await queryClient.invalidateQueries({ queryKey: ['units-of-measure'] });
      await queryClient.invalidateQueries({ queryKey: ['unit-of-measure', unit.id] });
      navigate(`/inventory/units-of-measure/${unit.id}`);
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
    return <LoadingBlock label="Ölçü birimi yükleniyor…" rows={5} />;
  }

  if (isEdit && existing.isError) {
    return (
      <Alert tone="danger" title="Ölçü birimi yüklenemedi">
        {toMessage(existing.error)}
      </Alert>
    );
  }

  if (isEdit && existing.data?.isArchived === true) {
    return (
      <Alert tone="danger" title="Düzenleme kapalı">
        Bu ölçü birimi arşivlendiği için artık düzenlenemez.
      </Alert>
    );
  }

  return (
    <section>
      <PageHeader
        title={isEdit ? 'Birimi Düzenle' : 'Yeni Birim'}
        description={
          isEdit
            ? 'Birim bilgilerini güncelleyin. Kaydetmeden çıkmak için İptal’e basın.'
            : 'Yeni bir ölçü birimi tanımlayın.'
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
          <CardHeader
            title="Birim Bilgileri"
            description="Zorunlu alanlar * ile işaretlenmiştir."
          />
          <CardBody className="grid gap-4 md:grid-cols-2">
            <Input
              label="Birim Kodu *"
              {...register('code', {
                required: 'Birim kodu zorunludur.',
                maxLength: { value: 20, message: 'Birim kodu en fazla 20 karakter olabilir.' },
              })}
              error={errors.code?.message}
            />

            <Input
              label="Birim Adı *"
              {...register('name', {
                required: 'Birim adı zorunludur.',
                maxLength: { value: 100, message: 'Birim adı en fazla 100 karakter olabilir.' },
              })}
              error={errors.name?.message}
            />

            <Input
              type="number"
              min={0}
              max={6}
              step={1}
              label="Miktar Hassasiyeti *"
              hint="Bu birimle girilebilecek en fazla ondalık basamak sayısı (0–6)."
              {...register('quantityScale', {
                valueAsNumber: true,
                required: 'Miktar hassasiyeti zorunludur.',
                min: { value: 0, message: 'Miktar hassasiyeti en az 0 olabilir.' },
                max: { value: 6, message: 'Miktar hassasiyeti en fazla 6 olabilir.' },
                validate: (value) =>
                  Number.isInteger(value) || 'Miktar hassasiyeti tam sayı olmalıdır.',
              })}
              error={errors.quantityScale?.message}
            />
          </CardBody>

          <CardFooter className="flex flex-wrap items-center justify-end gap-2">
            <Button
              type="button"
              variant="outline"
              onClick={() => navigate('/inventory/units-of-measure')}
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
